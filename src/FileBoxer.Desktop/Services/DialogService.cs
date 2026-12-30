using Avalonia.Controls;
using Avalonia.Platform.Storage;
using FileBoxer.Desktop.Localization;
using FileBoxer.Desktop.ViewModels.Dialogs;
using FileBoxer.Desktop.Views;
using FileBoxer.Maintenance;

namespace FileBoxer.Desktop.Services;

/// <summary>Shows real windows.</summary>
internal sealed class DialogService(Window mainWindow) : IDialogService {
    private readonly Stack<Window> _open = [];

    private Window Owner => _open.TryPeek(out Window? window) ? window : mainWindow;

    public async Task ShowAsync(DialogViewModel dialog) {
        DialogWindow window = new(dialog);
        Task closed = window.ShowDialog(Owner);
        _open.Push(window);
        try {
            await closed;
        } finally {
            _open.Pop();
        }
    }

    public void Show(DialogViewModel dialog) {
        new DialogWindow(dialog).Show(mainWindow);
    }

    public async Task<IReadOnlyList<string>> PickFilesAsync(string title, FileKind kind, bool allowMany) {
        IReadOnlyList<IStorageFile> files = await Owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions {
            Title = title, AllowMultiple = allowMany, FileTypeFilter = GetTypes(kind)
        });

        return GetPaths(files);
    }

    public async Task<string?> PickNewFileAsync(string title, FileKind kind, string suggestedName) {
        IStorageFile? file = await Owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions {
            Title = title,
            SuggestedFileName = suggestedName,
            DefaultExtension = Path.GetExtension(suggestedName).TrimStart('.'),
            FileTypeChoices = GetTypes(kind),
            ShowOverwritePrompt = true
        });

        return file?.TryGetLocalPath();
    }

    public async Task<IReadOnlyList<string>> PickFoldersAsync(string title, bool allowMany) {
        IReadOnlyList<IStorageFolder> folders = await Owner.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions {
            Title = title, AllowMultiple = allowMany
        });

        return GetPaths(folders);
    }

    private static List<string> GetPaths(IEnumerable<IStorageItem> items) {
        return [.. items.Select(item => item.TryGetLocalPath()).OfType<string>()];
    }

    private static List<FilePickerFileType> GetTypes(FileKind kind) {
        FilePickerFileType any = new(Localizer.Get("AllFiles")) { Patterns = ["*"] };
        return kind switch {
            FileKind.VirtualDisk => [new FilePickerFileType(Localizer.Get("DiskFiles")) { Patterns = ["*" + VirtualDisk.FileExtension] }, any],
            FileKind.Backup      => [new FilePickerFileType(Localizer.Get("BackupFiles")) { Patterns = ["*" + DiskBackup.FileExtension] }, any],
            _                    => [any]
        };
    }
}
