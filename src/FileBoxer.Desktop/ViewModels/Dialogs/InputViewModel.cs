using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FileBoxer.Desktop.Localization;

namespace FileBoxer.Desktop.ViewModels.Dialogs;

/// <summary>Asks for the name of a file or directory.</summary>
internal sealed partial class InputViewModel(string title, string label, string value, Func<string, bool>? isAvailable = null) : DialogViewModel {
    public override string Title => title;

    public string Label => label;

    [ObservableProperty]
    public partial string Value { get; set; } = value;

    [RelayCommand]
    private void Accept() {
        if (!DiskPath.IsValidName(Value)) {
            Error = Localizer.Get("ErrorInvalidName");
        } else if (isAvailable is not null && !isAvailable(Value)) {
            Error = Localizer.Get("ErrorAlreadyExists", Value);
        } else {
            CloseAccepted();
        }
    }
}
