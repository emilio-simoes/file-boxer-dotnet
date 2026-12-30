using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FileBoxer.Desktop.Localization;
using FileBoxer.Desktop.Services;
using FileBoxer.Search;

namespace FileBoxer.Desktop.ViewModels.Dialogs;

internal enum SearchComparison {
    Equal,
    AtLeast,
    AtMost,
    Between
}

/// <summary>Searches for files in a disk. The window can stay open while the disk is used.</summary>
internal sealed partial class SearchViewModel : DialogViewModel {
    private readonly DiskViewModel _disk;
    private readonly IDialogService _dialogs;

    public SearchViewModel(DiskViewModel disk, IDialogService dialogs, DiskPath directory) {
        _disk = disk;
        _dialogs = dialogs;
        Directory = directory;
        PatternType = PatternTypes[0];
        Kind = Kinds[0];
        SizeComparison = SizeComparisons[1];
        DateField = DateFields[0];
        DateComparison = DateComparisons[0];
    }

    public override string Title => Localizer.Get("SearchIn", _disk.Title);

    public override bool CanResize => true;

    public IReadOnlyList<Choice<PatternType>> PatternTypes { get; } = [
        new(Search.PatternType.Wildcard, Localizer.Get("MatchWildcard")),
        new(Search.PatternType.Contains, Localizer.Get("MatchContains")),
        new(Search.PatternType.Exact, Localizer.Get("MatchExact")),
        new(Search.PatternType.Regex, Localizer.Get("MatchRegex"))
    ];

    public IReadOnlyList<Choice<EntryKind?>> Kinds { get; } = [
        new(null, Localizer.Get("FilesAndFolders")),
        new(EntryKind.File, Localizer.Get("OnlyFiles")),
        new(EntryKind.Directory, Localizer.Get("OnlyFolders"))
    ];

    public IReadOnlyList<Choice<SearchComparison>> SizeComparisons { get; } = [
        new(SearchComparison.Equal, Localizer.Get("Equal")),
        new(SearchComparison.AtLeast, Localizer.Get("AtLeast")),
        new(SearchComparison.AtMost, Localizer.Get("AtMost")),
        new(SearchComparison.Between, Localizer.Get("Between"))
    ];

    public IReadOnlyList<Choice<SearchComparison>> DateComparisons { get; } = [
        new(SearchComparison.Equal, Localizer.Get("OnDay")),
        new(SearchComparison.AtLeast, Localizer.Get("Since")),
        new(SearchComparison.AtMost, Localizer.Get("Until")),
        new(SearchComparison.Between, Localizer.Get("Between"))
    ];

    public IReadOnlyList<Choice<DateField>> DateFields { get; } = [
        new(Search.DateField.Modified, Localizer.Get("ModifiedOn")),
        new(Search.DateField.Created, Localizer.Get("CreatedOn")),
        new(Search.DateField.Accessed, Localizer.Get("AccessedOn"))
    ];

    [ObservableProperty]
    public partial string Pattern { get; set; } = "*";

    [ObservableProperty]
    public partial Choice<PatternType> PatternType { get; set; }

    [ObservableProperty]
    public partial bool IsCaseSensitive { get; set; }

    [ObservableProperty]
    public partial DiskPath Directory { get; set; }

    [ObservableProperty]
    public partial Choice<EntryKind?> Kind { get; set; }

    [ObservableProperty]
    public partial bool FilterBySize { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NeedsSecondSize))]
    public partial Choice<SearchComparison> SizeComparison { get; set; }

    [ObservableProperty]
    public partial string FirstSize { get; set; } = "";

    [ObservableProperty]
    public partial string SecondSize { get; set; } = "";

    public bool NeedsSecondSize => SizeComparison.Value == SearchComparison.Between;

    [ObservableProperty]
    public partial bool FilterByDate { get; set; }

    [ObservableProperty]
    public partial Choice<DateField> DateField { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NeedsSecondDate))]
    public partial Choice<SearchComparison> DateComparison { get; set; }

    [ObservableProperty]
    public partial DateTime? FirstDate { get; set; } = DateTime.Today;

    [ObservableProperty]
    public partial DateTime? SecondDate { get; set; } = DateTime.Today;

    public bool NeedsSecondDate => DateComparison.Value == SearchComparison.Between;

    [ObservableProperty]
    public partial IReadOnlyList<EntryViewModel> Results { get; private set; } = [];

    [ObservableProperty]
    public partial string Summary { get; private set; } = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenFolderCommand), nameof(ShowPropertiesCommand))]
    public partial EntryViewModel? SelectedResult { get; set; }

    private bool HasSelection => SelectedResult is not null;

    [RelayCommand]
    private async Task SearchAsync(CancellationToken cancellationToken) {
        Error = "";
        if (!TryCreateQuery(out SearchQuery? query)) {
            return;
        }

        if (_disk.Operations.IsBusy) {
            Error = Localizer.Get("ErrorBusy");
            return;
        }

        try {
            IReadOnlyList<VirtualEntry> found = await Task.Run(() => _disk.Disk.Finder.Find(query, cancellationToken), cancellationToken);
            Results = [.. found.Select(entry => new EntryViewModel(entry))];
            Summary = Localizer.Get("ResultsFound", Results.Count);
        } catch (ArgumentException) {
            Error = Localizer.Get("ErrorInvalidPattern");
        } catch (Exception e) when (ErrorMessages.IsExpected(e)) {
            Error = ErrorMessages.Describe(e);
        }
    }

    [RelayCommand]
    private async Task ChangeFolderAsync() {
        SelectFolderViewModel dialog = new(_disk.Disk, _dialogs, Localizer.Get("ChangeFolder"), Directory, _disk.ShowHidden);
        await _dialogs.ShowAsync(dialog);
        if (dialog.IsAccepted) {
            Directory = dialog.Path;
        }
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void OpenFolder() {
        _disk.Reveal(SelectedResult!.Entry.Path);
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private Task ShowPropertiesAsync() {
        return _disk.ShowPropertiesAsync(SelectedResult!);
    }

    private bool TryCreateQuery(out SearchQuery query) {
        List<IEntryFilter> filters = [];
        query = new SearchQuery(Pattern.Length == 0 ? "*" : Pattern) {
            Directory = Directory,
            PatternType = Pattern.Length == 0 ? Search.PatternType.Wildcard : PatternType.Value,
            IgnoreCase = !IsCaseSensitive,
            IncludeHidden = _disk.ShowHidden,
            Kind = Kind.Value,
            Filters = filters
        };

        if (FilterBySize) {
            long second = 0;
            if (!TryParseSize(FirstSize, out long first) || (NeedsSecondSize && (!TryParseSize(SecondSize, out second) || second < first))) {
                Error = Localizer.Get("ErrorInvalidSizeRange");
                return false;
            }

            filters.Add(SizeComparison.Value switch {
                SearchComparison.Equal   => SizeFilter.Exactly(first),
                SearchComparison.AtLeast => SizeFilter.AtLeast(first),
                SearchComparison.AtMost  => SizeFilter.AtMost(first),
                _                        => SizeFilter.Between(first, second)
            });
        }

        if (FilterByDate) {
            if (FirstDate is not { } firstDate || (NeedsSecondDate && (SecondDate is null || SecondDate < firstDate))) {
                Error = Localizer.Get("ErrorInvalidDateRange");
                return false;
            }

            DateOnly first = DateOnly.FromDateTime(firstDate);
            filters.Add(DateComparison.Value switch {
                SearchComparison.Equal   => DateFilter.On(DateField.Value, first),
                SearchComparison.AtLeast => DateFilter.Since(DateField.Value, first),
                SearchComparison.AtMost  => DateFilter.Until(DateField.Value, first),
                _                        => DateFilter.Between(DateField.Value, first, DateOnly.FromDateTime(SecondDate!.Value))
            });
        }

        return true;
    }

    private static bool TryParseSize(string text, out long size) {
        return ByteSize.TryParse(Formatting.ToInvariantSize(text), out size);
    }
}
