using FileBoxer.Desktop.Services;
using FileBoxer.Desktop.ViewModels.Dialogs;
using FileBoxer.Shell;

namespace FileBoxer.Desktop.Tests;

/// <summary>Answers dialogs with what the test prepared.</summary>
internal sealed class FakeDialogs : IDialogService {
    public List<DialogViewModel> Shown { get; } = [];

    /// <summary>Gets or sets how to answer the dialogs. Without it, they are cancelled.</summary>
    public Func<DialogViewModel, Task>? Answer { get; set; }

    public Queue<string> Files { get; } = [];

    public IEnumerable<string> Errors => Shown.OfType<MessageViewModel>().Where(dialog => dialog.Kind == MessageKind.Error).Select(dialog => dialog.Message);

    public async Task ShowAsync(DialogViewModel dialog) {
        Shown.Add(dialog);
        if (Answer is not null) {
            await Answer(dialog);
        }
    }

    public void Show(DialogViewModel dialog) {
        Shown.Add(dialog);
    }

    public Task<IReadOnlyList<string>> PickFilesAsync(string title, FileKind kind, bool allowMany) {
        return Task.FromResult<IReadOnlyList<string>>(Files.TryDequeue(out string? file) ? [file] : []);
    }

    public Task<string?> PickNewFileAsync(string title, FileKind kind, string suggestedName) {
        return Task.FromResult(Files.TryDequeue(out string? file) ? file : null);
    }

    public Task<IReadOnlyList<string>> PickFoldersAsync(string title, bool allowMany) {
        return PickFilesAsync(title, FileKind.Any, allowMany);
    }

    /// <summary>Accepts questions and calls an action for other dialogs.</summary>
    public void AnswerYes(Action<DialogViewModel>? other = null) {
        Answer = dialog => {
            if (dialog is MessageViewModel message) {
                message.AcceptCommand.Execute(null);
            } else {
                other?.Invoke(dialog);
            }

            return Task.CompletedTask;
        };
    }
}

internal sealed class FakeSettings : ISettingsStore {
    public event EventHandler? Changed;

    public AppSettings Current { get; private set; } = new() { Language = "en-GB", LogFolder = Path.GetTempPath() };

    public void Update(Func<AppSettings, AppSettings> change) {
        Current = change(Current);
        Changed?.Invoke(this, EventArgs.Empty);
    }
}

internal sealed class FakeAssociation : IFileAssociation {
    public bool IsSupported => true;

    public bool IsAssociated { get; private set; }

    public void Associate(string applicationPath) {
        IsAssociated = true;
    }

    public void Dissociate() {
        IsAssociated = false;
    }
}
