using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FileBoxer.Desktop.Localization;
using FileBoxer.Desktop.Services;
using FileBoxer.Desktop.ViewModels.Dialogs;
using FileBoxer.FileSystem;
using FileBoxer.Transfer;

namespace FileBoxer.Desktop.ViewModels;

internal enum SortColumn {
    Name,
    Size,
    Type,
    Date
}

/// <summary>What the file list is showing.</summary>
internal readonly record struct DiskLocation(DiskPath Path, bool IsRecycleBin = false);

/// <summary>An open disk: the folder tree, the list of files and everything that can be done with them.</summary>
internal sealed partial class DiskViewModel : ViewModelBase, IDisposable {
    private readonly IDialogService _dialogs;
    private readonly ISettingsStore _settings;
    private readonly EntryClipboard _clipboard;
    private readonly ActivityLog _log;
    private readonly Stack<DiskLocation> _back = [];
    private readonly Stack<DiskLocation> _forward = [];
    private readonly DirectoryNodeViewModel _root;
    private readonly RecycleBinNodeViewModel _recycleBin = new();
    private SearchViewModel? _search;
    private bool _isSynchronising;

    public DiskViewModel(VirtualDisk disk, IDialogService dialogs, ISettingsStore settings, EntryClipboard clipboard, ActivityLog log) {
        Disk = disk;
        _dialogs = dialogs;
        _settings = settings;
        _clipboard = clipboard;
        _log = log;
        Operations = new OperationRunner(dialogs, log);
        _root = new DirectoryNodeViewModel(DiskPath.Root, "");
        Nodes = [_root, _recycleBin];
        Operations.PropertyChanged += (_, e) => {
            if (e.PropertyName == nameof(OperationRunner.IsBusy)) {
                NotifyCommands();
            }
        };

        _clipboard.Changed += OnClipboardChanged;
        Refresh();
    }

    public VirtualDisk Disk { get; }

    public OperationRunner Operations { get; }

    /// <summary>Gets the roots of the tree: the disk and its recycle bin.</summary>
    public IReadOnlyList<TreeNodeViewModel> Nodes { get; }

    public bool ShowHidden => _settings.Current.ShowHidden;

    [ObservableProperty]
    public partial string Title { get; private set; } = "";

    public string FilePath => Disk.Info.Location;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsInRecycleBin))]
    public partial DiskLocation Location { get; private set; }

    public bool IsInRecycleBin => Location.IsRecycleBin;

    /// <summary>Gets or sets the text of the address bar.</summary>
    [ObservableProperty]
    public partial string Address { get; set; } = "";

    [ObservableProperty]
    public partial TreeNodeViewModel? SelectedNode { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<EntryViewModel> Entries { get; private set; } = [];

    /// <summary>Gets the selected entries. The view keeps this collection up to date, and also follows it.</summary>
    public ObservableCollection<EntryViewModel> Selection { get; } = [];

    [ObservableProperty]
    public partial SortColumn SortColumn { get; private set; }

    [ObservableProperty]
    public partial bool IsSortDescending { get; private set; }

    [ObservableProperty]
    public partial string Status { get; private set; } = "";

    [ObservableProperty]
    public partial string SpaceStatus { get; private set; } = "";

    private DiskPath Directory => Location.Path;

    private bool IsIdle => !Operations.IsBusy;

    private bool CanGoBack => IsIdle && _back.Count > 0;

    private bool CanGoForward => IsIdle && _forward.Count > 0;

    private bool CanGoUp => IsIdle && (IsInRecycleBin || !Directory.IsRoot);

    private bool CanAdd => IsIdle && !IsInRecycleBin && !Disk.IsReadOnly;

    private bool HasSelection => IsIdle && Selection.Count > 0;

    private bool CanUseSelection => HasSelection && !IsInRecycleBin;

    private bool CanChangeSelection => CanUseSelection && !Disk.IsReadOnly;

    private bool CanRename => CanChangeSelection && Selection.Count == 1;

    private bool CanDelete => HasSelection && !Disk.IsReadOnly;

    private bool CanRestore => CanDelete && IsInRecycleBin;

    private bool CanEmptyRecycleBin => IsIdle && !Disk.IsReadOnly;

    private bool CanPaste => CanAdd && !_clipboard.IsEmpty;

    private DiskPath[] SelectedPaths => [.. Selection.Select(entry => entry.Entry.Path)];

    public void Dispose() {
        _clipboard.Changed -= OnClipboardChanged;
        _clipboard.Forget(this);
        _search?.Close();
        Disk.Dispose();
    }

    // Navigation

    /// <summary>Shows a directory or the recycle bin.</summary>
    public void Navigate(DiskLocation location) {
        if (location == Location) {
            return;
        }

        _back.Push(Location);
        _forward.Clear();
        Show(location);
    }

    /// <summary>Shows the directory of an entry and selects it.</summary>
    public void Reveal(DiskPath path) {
        Navigate(new DiskLocation(path.Parent));
        Select(path);
    }

    [RelayCommand(CanExecute = nameof(CanGoBack))]
    private void GoBack() {
        _forward.Push(Location);
        Show(_back.Pop());
    }

    [RelayCommand(CanExecute = nameof(CanGoForward))]
    private void GoForward() {
        _back.Push(Location);
        Show(_forward.Pop());
    }

    [RelayCommand(CanExecute = nameof(CanGoUp))]
    private void GoUp() {
        Navigate(new DiskLocation(IsInRecycleBin ? DiskPath.Root : Directory.Parent));
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task GoToAddressAsync() {
        if (string.Equals(Address.Trim(), Localizer.Get("RecycleBin"), StringComparison.OrdinalIgnoreCase)) {
            Navigate(new DiskLocation(DiskPath.Root, true));
        } else if (!DiskPath.TryParse(Address, out DiskPath path) || !Disk.Files.Exists(path)) {
            await _dialogs.ShowMessageAsync(Localizer.Get("Error"), Localizer.Get("ErrorNotFound", Address), MessageKind.Error);
            UpdateAddress();
        } else if (Disk.Files.FileExists(path)) {
            Reveal(path);
        } else {
            Navigate(new DiskLocation(path));
            UpdateAddress();
        }
    }

    /// <summary>Reads everything again from the disk.</summary>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    public void Refresh() {
        VirtualDiskInfo info = Disk.Info;
        Title = info.Label.Length > 0 ? info.Label : System.IO.Path.GetFileNameWithoutExtension(info.Location);
        _root.Name = Title;
        _recycleBin.Name = Localizer.Get("RecycleBin");
        _isSynchronising = true;
        try {
            _root.Synchronise(Disk, ShowHidden);
        } finally {
            _isSynchronising = false;
        }

        DiskPath path = Directory;
        while (!Disk.Files.DirectoryExists(path)) {
            path = path.Parent;
        }

        SpaceStatus = Localizer.Get("SpaceStatus", Formatting.Size(info.FreeSpace), Formatting.Size(info.MaximumLength));
        Show(Location with { Path = path });
    }

    private void Show(DiskLocation location) {
        // Going back can lead to a directory that was deleted in the meantime.
        while (!Disk.Files.DirectoryExists(location.Path)) {
            location = location with { Path = location.Path.Parent };
        }

        Location = location;
        LoadEntries();
        UpdateAddress();
        _isSynchronising = true;
        try {
            SelectedNode = IsInRecycleBin ? _recycleBin : _root.Reveal(location.Path);
        } finally {
            _isSynchronising = false;
        }

        NotifyCommands();
    }

    private void UpdateAddress() {
        Address = IsInRecycleBin ? Localizer.Get("RecycleBin") : Directory.Value;
    }

    partial void OnSelectedNodeChanged(TreeNodeViewModel? value) {
        if (_isSynchronising || !IsIdle) {
            return;
        }

        if (value is DirectoryNodeViewModel directory) {
            Navigate(new DiskLocation(directory.Path));
        } else if (value is RecycleBinNodeViewModel) {
            Navigate(new DiskLocation(DiskPath.Root, true));
        }
    }

    // List

    /// <summary>Sorts the list by a column, or inverts the order if it is already sorted by it.</summary>
    [RelayCommand]
    private void Sort(SortColumn column) {
        IsSortDescending = column == SortColumn && !IsSortDescending;
        SortColumn = column;
        DiskPath[] selected = SelectedPaths;
        LoadEntries();
        Select(selected);
    }

    /// <summary>Tells the view model that the view changed the selection.</summary>
    public void OnSelectionChanged() {
        UpdateStatus();
        NotifyCommands();
    }

    [RelayCommand]
    private void SelectAll() {
        Selection.Clear();
        foreach (EntryViewModel entry in Entries) {
            Selection.Add(entry);
        }

        OnSelectionChanged();
    }

    private void Select(params DiskPath[] paths) {
        HashSet<DiskPath> wanted = [.. paths];
        Selection.Clear();
        foreach (EntryViewModel entry in Entries.Where(entry => !entry.IsRecycled && wanted.Contains(entry.Entry.Path))) {
            Selection.Add(entry);
        }

        OnSelectionChanged();
    }

    private void LoadEntries() {
        IEnumerable<EntryViewModel> entries = IsInRecycleBin ?
            Disk.RecycleBin.List().Select(item => new EntryViewModel(item)) :
            Disk.Files.List(Directory, ShowHidden).Select(entry => new EntryViewModel(entry));

        IOrderedEnumerable<EntryViewModel> directoriesFirst = entries.OrderByDescending(entry => entry.IsDirectory);
        StringComparer comparer = StringComparer.Create(Localizer.Instance.Culture, true);
        IOrderedEnumerable<EntryViewModel> sorted = SortColumn switch {
            SortColumn.Size => ThenBy(directoriesFirst, entry => entry.Length ?? 0),
            SortColumn.Type => ThenBy(directoriesFirst, entry => entry.TypeText, comparer),
            SortColumn.Date => ThenBy(directoriesFirst, entry => entry.Date),
            _               => ThenBy(directoriesFirst, entry => entry.Name, comparer)
        };

        Selection.Clear();
        Entries = [.. sorted.ThenBy(entry => entry.Name, comparer)];
        UpdateStatus();
    }

    private IOrderedEnumerable<EntryViewModel> ThenBy<T>(IOrderedEnumerable<EntryViewModel> entries, Func<EntryViewModel, T> key,
        IComparer<T>? comparer = null) {
        return IsSortDescending ? entries.ThenByDescending(key, comparer) : entries.ThenBy(key, comparer);
    }

    private void UpdateStatus() {
        Status = Selection.Count > 0 ?
            Localizer.Get("SelectionStatus", Selection.Count, Formatting.Size(Selection.Sum(entry => entry.Length ?? 0))) :
            Localizer.Get("FolderContents", Entries.Count(entry => !entry.IsDirectory), Entries.Count(entry => entry.IsDirectory));
    }

    private void NotifyCommands() {
        IRelayCommand[] commands = [
            GoBackCommand, GoForwardCommand, GoUpCommand, GoToAddressCommand, RefreshCommand, OpenCommand, AddFilesCommand, AddFolderCommand,
            CreateFolderCommand, ExportCommand, BeginRenameCommand, RecycleCommand, DeleteCommand, RestoreCommand, EmptyRecycleBinCommand,
            CutCommand, CopyCommand, PasteCommand, MoveToCommand, CopyToCommand, ShowSelectionPropertiesCommand, ShowDiskPropertiesCommand,
            SearchCommand, FormatCommand, DefragmentCommand, VerifyCommand, BackupCommand
        ];

        foreach (IRelayCommand command in commands) {
            command.NotifyCanExecuteChanged();
        }
    }

    // Entries

    /// <summary>Opens a directory. A file is extracted, or its properties are shown, according to the options.</summary>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task OpenAsync(EntryViewModel? entry) {
        entry ??= Selection.FirstOrDefault();
        if (entry is null) {
            return;
        }

        if (entry.IsRecycled) {
            await ShowPropertiesAsync(entry);
        } else if (entry.IsDirectory) {
            Navigate(new DiskLocation(entry.Entry.Path));
        } else if (_settings.Current.DoubleClickShowsProperties) {
            await ShowPropertiesAsync(entry);
        } else {
            await ExportAsync([entry.Entry.Path]);
        }
    }

    [RelayCommand(CanExecute = nameof(CanAdd))]
    private async Task AddFilesAsync() {
        await ImportAsync(await _dialogs.PickFilesAsync(Localizer.Get("AddFiles"), FileKind.Any, true), Directory);
    }

    [RelayCommand(CanExecute = nameof(CanAdd))]
    private async Task AddFolderAsync() {
        await ImportAsync(await _dialogs.PickFoldersAsync(Localizer.Get("ImportFolder"), true), Directory);
    }

    /// <summary>Adds files and folders of the host to a directory of the disk.</summary>
    public async Task ImportAsync(IReadOnlyList<string> sources, DiskPath target) {
        if (sources.Count == 0 || !IsIdle || Disk.IsReadOnly) {
            return;
        }

        await Operations.RunWithConfirmationAsync(Localizer.Get("Importing"), (overwrite, progress, cancellationToken) =>
            Disk.Transfer.Import(sources, target, new TransferOptions { Overwrite = overwrite }, progress, cancellationToken));
        Refresh();
    }

    [RelayCommand(CanExecute = nameof(CanAdd))]
    private async Task CreateFolderAsync() {
        DiskPath parent = Directory;
        InputViewModel dialog = new(Localizer.Get("CreateFolder"), Localizer.Get("Name"), GetFreeName(parent, Localizer.Get("NewFolder")),
            name => !Disk.Files.Exists(parent.Combine(name)));
        await _dialogs.ShowAsync(dialog);
        if (dialog.IsAccepted && await ChangeAsync(() => Disk.Files.CreateDirectory(parent.Combine(dialog.Value)))) {
            Select(parent.Combine(dialog.Value));
        }
    }

    [RelayCommand(CanExecute = nameof(CanUseSelection))]
    private Task ExportAsync() {
        return ExportAsync(SelectedPaths);
    }

    private async Task ExportAsync(DiskPath[] paths) {
        if (await _dialogs.PickFolderAsync(Localizer.Get("ExportTo")) is not { } folder) {
            return;
        }

        if (await Operations.RunWithConfirmationAsync(Localizer.Get("Exporting"), (overwrite, progress, cancellationToken) =>
                Disk.Transfer.Export(paths, folder, new TransferOptions { Overwrite = overwrite }, progress, cancellationToken))) {
            Status = Localizer.Get("ExportedTo", folder);
        }
    }

    [RelayCommand(CanExecute = nameof(CanRename))]
    private void BeginRename() {
        EntryViewModel entry = Selection[0];
        entry.NewName = entry.Name;
        entry.IsRenaming = true;
    }

    /// <summary>Applies or discards the name that the user wrote in the list.</summary>
    public async Task EndRenameAsync(EntryViewModel entry, bool accept) {
        if (!entry.IsRenaming) {
            return;
        }

        entry.IsRenaming = false;
        string name = entry.NewName.Trim();
        if (accept && name != entry.Name && await ChangeAsync(() => Disk.Files.Rename(entry.Entry.Path, name))) {
            Select(entry.Entry.Path.Parent.Combine(name));
        }
    }

    [RelayCommand(CanExecute = nameof(CanChangeSelection))]
    private async Task RecycleAsync() {
        DiskPath[] paths = SelectedPaths;
        if (await _dialogs.ConfirmAsync(Localizer.Get("SendToRecycleBin"), Localizer.Get("ConfirmRecycle", paths.Length))) {
            await ChangeManyAsync(Localizer.Get("SendToRecycleBin"), paths, (path, force) => Disk.RecycleBin.Recycle(path, force));
        }
    }

    [RelayCommand(CanExecute = nameof(CanDelete))]
    private async Task DeleteAsync() {
        EntryViewModel[] entries = [.. Selection];
        if (!await _dialogs.ConfirmAsync(Localizer.Get("Delete"), Localizer.Get("ConfirmDelete", entries.Length))) {
            return;
        }

        await ChangeManyAsync(Localizer.Get("Delete"), entries, (entry, force) => {
            if (entry.RecycledId is { } id) {
                Disk.RecycleBin.Delete(id);
            } else {
                Disk.Files.Delete(entry.Entry.Path, true, force);
            }
        });
    }

    [RelayCommand(CanExecute = nameof(CanRestore))]
    private Task<bool> RestoreAsync() {
        EntryViewModel[] entries = [.. Selection];
        return ChangeAsync(() => {
            using DiskTransaction transaction = Disk.BeginTransaction();
            foreach (EntryViewModel entry in entries) {
                DiskPath original = entry.Entry.Path;
                DiskPath target = Disk.Files.Exists(original) ? original.Parent.Combine(GetFreeName(original.Parent, original.Name)) : original;
                Disk.RecycleBin.Restore(entry.RecycledId!.Value, target);
            }

            transaction.Commit();
        });
    }

    [RelayCommand(CanExecute = nameof(CanEmptyRecycleBin))]
    private async Task EmptyRecycleBinAsync() {
        int count = Disk.RecycleBin.List().Count;
        if (count > 0 && await _dialogs.ConfirmAsync(Localizer.Get("EmptyRecycleBin"), Localizer.Get("ConfirmDelete", count))) {
            await ChangeAsync(() => Disk.RecycleBin.Empty());
        }
    }

    [RelayCommand(CanExecute = nameof(CanChangeSelection))]
    private void Cut() {
        _clipboard.Set(this, SelectedPaths, true);
    }

    [RelayCommand(CanExecute = nameof(CanUseSelection))]
    private void Copy() {
        _clipboard.Set(this, SelectedPaths, false);
    }

    [RelayCommand(CanExecute = nameof(CanPaste))]
    private async Task PasteAsync() {
        DiskViewModel source = _clipboard.Source!;
        bool isMove = _clipboard.IsCut;
        if (await TransferAsync(source, _clipboard.Paths, Directory, isMove) && isMove) {
            _clipboard.Clear();
        }
    }

    [RelayCommand(CanExecute = nameof(CanChangeSelection))]
    private Task MoveToAsync() {
        return TransferToSelectedFolderAsync(Localizer.Get("MoveTo"), true);
    }

    [RelayCommand(CanExecute = nameof(CanChangeSelection))]
    private Task CopyToAsync() {
        return TransferToSelectedFolderAsync(Localizer.Get("CopyTo"), false);
    }

    private async Task TransferToSelectedFolderAsync(string title, bool isMove) {
        DiskPath[] paths = SelectedPaths;
        SelectFolderViewModel dialog = new(Disk, _dialogs, title.TrimEnd('.', '…'), Directory, ShowHidden);
        await _dialogs.ShowAsync(dialog);
        if (dialog.IsAccepted) {
            await TransferAsync(this, paths, dialog.Path, isMove);
        } else {
            // A folder may have been created in the dialog.
            Refresh();
        }
    }

    /// <summary>Moves or copies entries of this disk, or of another one, to a directory of this disk.</summary>
    public async Task<bool> TransferAsync(DiskViewModel source, IReadOnlyList<DiskPath> paths, DiskPath target, bool isMove) {
        if (paths.Count == 0 || !IsIdle || !source.IsIdle || Disk.IsReadOnly) {
            return false;
        }

        // Moving something to where it already is changes nothing.
        if (isMove && source == this && paths.All(path => path.Parent == target)) {
            return true;
        }

        string description = Localizer.Get(isMove ? "Moving" : "Copying");
        bool isDone = await Operations.RunWithConfirmationAsync(description, (overwrite, progress, cancellationToken) => {
            if (source == this) {
                Relocate(paths, target, isMove, overwrite);
            } else {
                DiskCopier.Copy(source.Disk, paths, Disk, target, overwrite, progress, cancellationToken);
                if (isMove) {
                    using DiskTransaction transaction = source.Disk.BeginTransaction();
                    foreach (DiskPath path in paths) {
                        source.Disk.Files.Delete(path, true, true);
                    }

                    transaction.Commit();
                }
            }
        });

        Refresh();
        if (source != this) {
            source.Refresh();
        }

        return isDone;
    }

    private void Relocate(IReadOnlyList<DiskPath> paths, DiskPath target, bool isMove, bool overwrite) {
        using DiskTransaction transaction = Disk.BeginTransaction();
        foreach (DiskPath path in paths) {
            if (isMove) {
                if (path.Parent != target) {
                    Disk.Files.Move(path, target.Combine(path.Name), overwrite);
                }
            } else {
                // A copy next to the original needs another name.
                string name = path.Parent == target ? GetFreeName(target, path.Name) : path.Name;
                Disk.Files.Copy(path, target.Combine(name), overwrite);
            }
        }

        transaction.Commit();
    }

    // Dialogs

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private Task ShowSelectionPropertiesAsync() {
        return ShowPropertiesAsync(Selection[0]);
    }

    public async Task ShowPropertiesAsync(EntryViewModel entry) {
        if (!IsIdle) {
            return;
        }

        EntryPropertiesViewModel dialog;
        try {
            dialog = new EntryPropertiesViewModel(Disk, entry);
        } catch (EntryNotFoundException e) {
            // Search results can be out of date.
            await _dialogs.ShowErrorAsync(e);
            return;
        }

        await _dialogs.ShowAsync(dialog);
        if (dialog.IsAccepted) {
            Refresh();
        }
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task ShowDiskPropertiesAsync() {
        DiskPropertiesViewModel dialog = new(Disk, _dialogs);
        await _dialogs.ShowAsync(dialog);
        if (dialog.IsAccepted) {
            Refresh();
        }
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void Search() {
        _search?.Close();
        SearchViewModel search = new(this, _dialogs, Directory);
        search.CloseRequested += (_, _) => _search = _search == search ? null : _search;
        _search = search;
        _dialogs.Show(search);
    }

    // Maintenance

    [RelayCommand(CanExecute = nameof(CanEmptyRecycleBin))]
    private async Task FormatAsync() {
        if (await _dialogs.ConfirmAsync(Localizer.Get("FormatTitle"), Localizer.Get("ConfirmFormat", Title))) {
            await ChangeAsync(Disk.Maintenance.Format);
        }
    }

    [RelayCommand(CanExecute = nameof(CanEmptyRecycleBin))]
    private async Task DefragmentAsync() {
        long before = Disk.Info.Length;
        if (await Operations.RunAsync(Localizer.Get("Defragmenting"), Disk.Maintenance.Defragment)) {
            Refresh();
            Status = Localizer.Get("Defragmented", Formatting.Size(before), Formatting.Size(Disk.Info.Length));
        }
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task VerifyAsync() {
        Maintenance.VerificationResult? result = null;
        if (!await Operations.RunAsync(Localizer.Get("Verifying"), (progress, cancellationToken) =>
                result = Disk.Maintenance.Verify(progress, cancellationToken))) {
            return;
        }

        string message = result!.IsHealthy ?
            Localizer.Get("VerifiedHealthy", result.CheckedFiles) :
            Localizer.Get("VerifiedDamaged", string.Join(Environment.NewLine, result.DamagedFiles.Take(20)));
        await _dialogs.ShowMessageAsync(Localizer.Get("VerifyTitle"), message, result.IsHealthy ? MessageKind.Information : MessageKind.Error);
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task BackupAsync() {
        string suggestion = System.IO.Path.GetFileNameWithoutExtension(FilePath) + FileBoxer.Maintenance.DiskBackup.FileExtension;
        if (await _dialogs.PickNewFileAsync(Localizer.Get("BackupTitle"), FileKind.Backup, suggestion) is { } path &&
            // The file picker already asked whether to replace the file.
            await Operations.RunAsync(Localizer.Get("BackingUp"), (progress, cancellationToken) =>
                Disk.Maintenance.Backup(path, true, progress, cancellationToken))) {
            Status = Localizer.Get("BackupCreated", path);
        }
    }

    // Changes

    private void OnClipboardChanged(object? sender, EventArgs e) {
        PasteCommand.NotifyCanExecuteChanged();
    }

    private Task<bool> ChangeManyAsync<T>(string description, IReadOnlyList<T> items, Action<T, bool> change) {
        return RefreshAfterAsync(Operations.RunWithConfirmationAsync(description, (force, _, cancellationToken) => {
            using DiskTransaction transaction = Disk.BeginTransaction();
            foreach (T item in items) {
                cancellationToken.ThrowIfCancellationRequested();
                change(item, force);
            }

            transaction.Commit();
        }));
    }

    private async Task<bool> RefreshAfterAsync(Task<bool> operation) {
        bool result = await operation;
        Refresh();
        return result;
    }

    /// <summary>Makes a change that is always fast.</summary>
    private async Task<bool> ChangeAsync(Action change) {
        try {
            change();
        } catch (Exception e) when (ErrorMessages.IsExpected(e)) {
            _log.Add(e);
            Refresh();
            await _dialogs.ShowErrorAsync(e);
            return false;
        }

        Refresh();
        return true;
    }

    /// <summary>Adds a number to a name until nothing else has it.</summary>
    private string GetFreeName(DiskPath directory, string name) {
        if (!Disk.Files.Exists(directory.Combine(name))) {
            return name;
        }

        string extension = Disk.Files.DirectoryExists(directory.Combine(name)) ? "" : System.IO.Path.GetExtension(name);
        string start = name[..^extension.Length];
        for (int i = 2;; i++) {
            string candidate = $"{start} ({i}){extension}";
            if (!Disk.Files.Exists(directory.Combine(candidate))) {
                return candidate;
            }
        }
    }
}
