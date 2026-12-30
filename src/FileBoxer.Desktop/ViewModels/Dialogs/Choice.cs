namespace FileBoxer.Desktop.ViewModels.Dialogs;

/// <summary>A value in a list, with the text that represents it.</summary>
internal sealed record Choice<T>(T Value, string Text) {
    public override string ToString() {
        return Text;
    }
}
