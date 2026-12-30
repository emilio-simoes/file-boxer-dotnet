using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FileBoxer.Desktop.Localization;
using FileBoxer.Desktop.Services;
using FileBoxer.Desktop.ViewModels.Dialogs;
using FileBoxer.Maintenance;
using FileBoxer.Shell;

namespace FileBoxer.Desktop.ViewModels;

/// <summary>The main window: the open disks and everything that is not about one of them in particular.</summary>
internal sealed partial class MainViewModel : ViewModelBase {
    private readonly IDialogService _dialogs;
    private readonly ISettingsStore _settings;
    private readonly IFileAssociation _association;
    private readonly EntryClipboard _clipboard = new();
    private AppSettings _previousSettings;

    public MainViewModel(IDialogService dialogs, ISettingsStore settings, IFileAssociation association, ActivityLog log) {
        _dialogs = dialogs;
        _settings = settings;
        _association = association;
        Log = log;
        Operations = new OperationRunner(dialogs, log);
        _previousSettings = settings.Current;
        IsLogVisible = settings.Current.DebugMode;
        _settings.Changed += OnSettingsChanged;
        Localizer.Instance.LanguageChanged += (_, _) => {
            foreach (DiskViewModel disk in Disks.Where(disk => !disk.Operations.IsBusy)) {
                disk.Refresh();
            }
        };
    }

    /// <summary>Occurs when the user wants to close the application.</summary>
    public event EventHandler? ExitRequested;

    public ActivityLog Log { get; }

    /// <summary>Gets the operations that do not belong to an open disk.</summary>
    public OperationRunner Operations { get; }

    public ObservableCollection<DiskViewModel> Disks { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDisk), nameof(WindowTitle))]
    [NotifyCanExecuteChangedFor(nameof(CloseDiskCommand), nameof(CloseAllCommand))]
    public partial DiskViewModel? ActiveDisk { get; set; }

    public bool HasDisk => ActiveDisk is not null;

    public string WindowTitle => ActiveDisk is null ? "FileBoxer" : $"{ActiveDisk.Title} - FileBoxer";

    public IReadOnlyList<string> RecentFiles => _settings.Current.RecentFiles;

    public bool HasRecentFiles => RecentFiles.Count > 0;

    public bool IsDebugMode => _settings.Current.DebugMode;

    public bool SaveLogOnExit {
        get => _settings.Current.SaveLogOnExit;
        set => _settings.Update(current => current with { SaveLogOnExit = value });
    }

    public bool ShowFolderTree {
        get => _settings.Current.ShowFolderTree;
        set => _settings.Update(current => current with { ShowFolderTree = value });
    }

    public ViewMode ViewMode => _settings.Current.ViewMode;

    public bool IsLargeIcons => ViewMode == ViewMode.LargeIcons;

    public bool IsSmallIcons => ViewMode == ViewMode.SmallIcons;

    public bool IsList => ViewMode == ViewMode.List;

    public bool IsDetails => ViewMode == ViewMode.Details;

    public bool IsTiles => ViewMode == ViewMode.Tiles;

    [ObservableProperty]
    public partial bool IsLogVisible { get; set; }

    [RelayCommand]
    private void SetViewMode(ViewMode mode) {
        _settings.Update(current => current with { ViewMode = mode });
    }

    // Disks

    [RelayCommand]
    private async Task NewDiskAsync() {
        NewDiskViewModel dialog = new(_dialogs, _settings.Current.AdvancedMode);
        await _dialogs.ShowAsync(dialog);
        if (dialog.Disk is not null) {
            AddDisk(dialog.Disk);
        }
    }

    [RelayCommand]
    private async Task OpenDiskAsync() {
        foreach (string path in await _dialogs.PickFilesAsync(Localizer.Get("OpenDisk"), FileKind.VirtualDisk, true)) {
            await OpenAsync(path);
        }
    }

    /// <summary>Opens a disk, asking for its password if needed. A disk that is already open is activated.</summary>
    [RelayCommand]
    public async Task OpenAsync(string path) {
        path = Path.GetFullPath(path);
        if (Disks.FirstOrDefault(disk => disk.FilePath == path) is { } existing) {
            ActiveDisk = existing;
            return;
        }

        if (!File.Exists(path)) {
            _settings.Update(current => current.WithoutRecentFile(path));
            await _dialogs.ShowErrorAsync(new FileNotFoundException(null, path));
            return;
        }

        try {
            VirtualDisk? disk;
            if (VirtualDisk.ReadHeader(path).IsEncrypted) {
                PasswordViewModel dialog = new(path, password => OpenFileAsync(path, password));
                await _dialogs.ShowAsync(dialog);
                disk = dialog.Disk;
            } else {
                disk = await OpenFileAsync(path, null);
            }

            if (disk is not null) {
                AddDisk(disk);
            }
        } catch (Exception e) when (ErrorMessages.IsExpected(e)) {
            Log.Add(e);
            await _dialogs.ShowErrorAsync(e);
        }
    }

    [RelayCommand(CanExecute = nameof(HasDisk))]
    private async Task CloseDiskAsync(DiskViewModel? disk) {
        disk ??= ActiveDisk;
        if (disk is null) {
            return;
        }

        disk.Operations.Cancel();
        await disk.Operations.Completion;
        int index = Disks.IndexOf(disk);
        Disks.Remove(disk);
        ActiveDisk = Disks.Count == 0 ? null : Disks[Math.Clamp(index, 0, Disks.Count - 1)];
        Log.Add(Localizer.Get("DiskClosed", disk.FilePath));
        disk.Dispose();
    }

    [RelayCommand(CanExecute = nameof(HasDisk))]
    private async Task CloseAllAsync() {
        foreach (DiskViewModel disk in Disks.ToList()) {
            await CloseDiskAsync(disk);
        }
    }

    [RelayCommand]
    private void ActivateDisk(DiskViewModel disk) {
        ActiveDisk = disk;
    }

    [RelayCommand]
    private void Exit() {
        ExitRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Closes everything before the application ends.</summary>
    public async Task ShutdownAsync() {
        Operations.Cancel();
        await Operations.Completion;
        await CloseAllAsync();
        if (_settings.Current is { DebugMode: true, SaveLogOnExit: true } && Log.Entries.Count > 0) {
            try {
                Log.Save(_settings.Current.LogFolder);
            } catch (Exception e) when (ErrorMessages.IsExpected(e)) {
                // There is nobody to tell at this point.
            }
        }
    }

    private static Task<VirtualDisk> OpenFileAsync(string path, string? password) {
        return Task.Run(() => {
            try {
                return VirtualDisk.Open(path, password);
            } catch (UnauthorizedAccessException) {
                // Disks in protected folders can still be read.
                return VirtualDisk.Open(path, password, true);
            }
        });
    }

    private void AddDisk(VirtualDisk disk) {
        DiskViewModel viewModel = new(disk, _dialogs, _settings, _clipboard, Log);
        viewModel.PropertyChanged += (_, e) => {
            if (e.PropertyName == nameof(DiskViewModel.Title)) {
                OnPropertyChanged(nameof(WindowTitle));
            }
        };

        Disks.Add(viewModel);
        ActiveDisk = viewModel;
        _settings.Update(current => current.WithRecentFile(viewModel.FilePath));
        Log.Add(Localizer.Get("DiskOpened", viewModel.FilePath));
    }

    // Tools

    [RelayCommand]
    private async Task BackupFileAsync() {
        if (await _dialogs.PickFileAsync(Localizer.Get("BackupChooseDisk"), FileKind.VirtualDisk) is not { } source) {
            return;
        }

        if (Disks.FirstOrDefault(disk => disk.FilePath == source) is { } open) {
            ActiveDisk = open;
            await open.BackupCommand.ExecuteAsync(null);
            return;
        }

        string suggestion = Path.GetFileNameWithoutExtension(source) + DiskBackup.FileExtension;
        if (await _dialogs.PickNewFileAsync(Localizer.Get("BackupTitle"), FileKind.Backup, suggestion) is { } target &&
            await Operations.RunAsync(Localizer.Get("BackingUp"), (progress, cancellationToken) =>
                DiskBackup.Create(source, target, true, progress, cancellationToken))) {
            await _dialogs.ShowMessageAsync(Localizer.Get("BackupTitle"), Localizer.Get("BackupCreated", target));
        }
    }

    [RelayCommand]
    private async Task RestoreBackupAsync() {
        if (await _dialogs.PickFileAsync(Localizer.Get("RestoreChooseBackup"), FileKind.Backup) is not { } source) {
            return;
        }

        string suggestion = Path.GetFileNameWithoutExtension(source) + VirtualDisk.FileExtension;
        if (await _dialogs.PickNewFileAsync(Localizer.Get("RestoreTitle"), FileKind.VirtualDisk, suggestion) is not { } target) {
            return;
        }

        if (Disks.Any(disk => disk.FilePath == target)) {
            await _dialogs.ShowMessageAsync(Localizer.Get("RestoreTitle"), Localizer.Get("ErrorDiskIsOpen"), MessageKind.Error);
        } else if (await Operations.RunAsync(Localizer.Get("Restoring"), (progress, cancellationToken) =>
                       DiskBackup.Restore(source, target, true, progress, cancellationToken))) {
            await OpenAsync(target);
        }
    }

    [RelayCommand]
    private Task ShowOptionsAsync() {
        return _dialogs.ShowAsync(new OptionsViewModel(_settings, _dialogs, _association));
    }

    [RelayCommand]
    private Task ShowAboutAsync() {
        return _dialogs.ShowAsync(new AboutViewModel());
    }

    // Log

    [RelayCommand]
    private async Task SaveLogAsync() {
        try {
            string path = Log.Save(_settings.Current.LogFolder);
            Log.Add(Localizer.Get("LogSaved", path));
        } catch (Exception e) when (ErrorMessages.IsExpected(e)) {
            await _dialogs.ShowErrorAsync(e);
        }
    }

    [RelayCommand]
    private void ClearLog() {
        Log.Clear();
    }

    [RelayCommand]
    private async Task SaveAndClearLogAsync() {
        try {
            Log.Save(_settings.Current.LogFolder);
            Log.Clear();
        } catch (Exception e) when (ErrorMessages.IsExpected(e)) {
            await _dialogs.ShowErrorAsync(e);
        }
    }

    private void OnSettingsChanged(object? sender, EventArgs e) {
        AppSettings previous = _previousSettings;
        AppSettings current = _previousSettings = _settings.Current;
        if (previous.DebugMode != current.DebugMode) {
            IsLogVisible = current.DebugMode;
        }

        Localizer.Instance.SetLanguage(current.Language);
        if (previous.ShowHidden != current.ShowHidden) {
            foreach (DiskViewModel disk in Disks.Where(disk => !disk.Operations.IsBusy)) {
                disk.Refresh();
            }
        }

        // An empty name means that every property may have changed.
        OnPropertyChanged("");
    }
}
