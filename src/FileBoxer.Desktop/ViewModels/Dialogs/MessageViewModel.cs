using CommunityToolkit.Mvvm.Input;

namespace FileBoxer.Desktop.ViewModels.Dialogs;

internal enum MessageKind {
    Information,
    Question,
    Error
}

/// <summary>Shows a message, or asks a question.</summary>
internal sealed partial class MessageViewModel(string title, string message, MessageKind kind) : DialogViewModel {
    public override string Title => title;

    public string Message => message;

    public MessageKind Kind => kind;

    public bool IsQuestion => kind == MessageKind.Question;

    public string IconKey => kind switch {
        MessageKind.Question => "QuestionIcon",
        MessageKind.Error    => "ErrorIcon",
        _                    => "InformationIcon"
    };

    [RelayCommand]
    private void Accept() {
        CloseAccepted();
    }
}
