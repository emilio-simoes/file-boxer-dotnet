using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FileBoxer.Desktop.Localization;
using FileBoxer.Desktop.Services;

namespace FileBoxer.Desktop.ViewModels.Dialogs;

/// <summary>Chooses a directory of a virtual disk, or creates one.</summary>
internal sealed partial class SelectFolderViewModel : DialogViewModel {
    private readonly VirtualDisk _disk;
    private readonly IDialogService _dialogs;
    private readonly string _title;
    private readonly bool _showHidden;

    public SelectFolderViewModel(VirtualDisk disk, IDialogService dialogs, string title, DiskPath selected, bool showHidden) {
        _disk = disk;
        _dialogs = dialogs;
        _title = title;
        _showHidden = showHidden;
        Root = new DirectoryNodeViewModel(DiskPath.Root, disk.Info.Label);
        Roots = [Root];
        Root.Synchronise(disk, showHidden);
        Selected = Root.Reveal(selected);
    }

    public override string Title => _title;

    public override bool CanResize => true;

    public DirectoryNodeViewModel Root { get; }

    public IReadOnlyList<DirectoryNodeViewModel> Roots { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Path))]
    [NotifyCanExecuteChangedFor(nameof(AcceptCommand), nameof(CreateFolderCommand))]
    public partial DirectoryNodeViewModel? Selected { get; set; }

    public DiskPath Path => Selected?.Path ?? DiskPath.Root;

    private bool HasSelection => Selected is not null;

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void Accept() {
        CloseAccepted();
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private async Task CreateFolderAsync() {
        InputViewModel input = new(Localizer.Get("CreateFolder"), Localizer.Get("Name"), Localizer.Get("NewFolder"),
            name => !_disk.Files.Exists(Path.Combine(name)));
        await _dialogs.ShowAsync(input);
        if (!input.IsAccepted) {
            return;
        }

        try {
            DiskPath created = _disk.Files.CreateDirectory(Path.Combine(input.Value)).Path;
            Root.Synchronise(_disk, _showHidden);
            Selected = Root.Reveal(created);
        } catch (Exception e) when (ErrorMessages.IsExpected(e)) {
            Error = ErrorMessages.Describe(e);
        }
    }
}
