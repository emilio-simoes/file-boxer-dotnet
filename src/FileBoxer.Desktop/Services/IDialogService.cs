using FileBoxer.Desktop.ViewModels.Dialogs;

namespace FileBoxer.Desktop.Services;

/// <summary>The kinds of files that the application works with.</summary>
internal enum FileKind {
    VirtualDisk,
    Backup,
    Any
}

/// <summary>Shows dialogs. View models depend on this instead of on windows, so they can be tested.</summary>
internal interface IDialogService {
    /// <summary>Shows a dialog and waits until it is closed.</summary>
    Task ShowAsync(DialogViewModel dialog);

    /// <summary>Shows a dialog that does not block the main window.</summary>
    void Show(DialogViewModel dialog);

    /// <summary>Asks for existing files.</summary>
    Task<IReadOnlyList<string>> PickFilesAsync(string title, FileKind kind, bool allowMany);

    /// <summary>Asks for the path of a new file. The system confirms the replacement of existing ones.</summary>
    Task<string?> PickNewFileAsync(string title, FileKind kind, string suggestedName);

    /// <summary>Asks for existing folders.</summary>
    Task<IReadOnlyList<string>> PickFoldersAsync(string title, bool allowMany);
}

/// <summary>Shortcuts for the most common dialogs.</summary>
internal static class DialogServiceExtensions {
    public static async Task<string?> PickFileAsync(this IDialogService dialogs, string title, FileKind kind) {
        return await dialogs.PickFilesAsync(title, kind, false) is [{ } path, ..] ? path : null;
    }

    public static async Task<string?> PickFolderAsync(this IDialogService dialogs, string title) {
        return await dialogs.PickFoldersAsync(title, false) is [{ } path, ..] ? path : null;
    }

    public static async Task<bool> ConfirmAsync(this IDialogService dialogs, string title, string message) {
        MessageViewModel dialog = new(title, message, MessageKind.Question);
        await dialogs.ShowAsync(dialog);
        return dialog.IsAccepted;
    }

    public static Task ShowMessageAsync(this IDialogService dialogs, string title, string message, MessageKind kind = MessageKind.Information) {
        return dialogs.ShowAsync(new MessageViewModel(title, message, kind));
    }

    public static Task ShowErrorAsync(this IDialogService dialogs, Exception exception) {
        return dialogs.ShowMessageAsync(Localization.Localizer.Get("Error"), Localization.ErrorMessages.Describe(exception), MessageKind.Error);
    }
}
