using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FileBoxer.Desktop.Localization;

namespace FileBoxer.Desktop.ViewModels.Dialogs;

/// <summary>Asks for the password of a disk and opens it. It stays open until the password is right.</summary>
internal sealed partial class PasswordViewModel(string path, Func<string, Task<VirtualDisk>> open) : DialogViewModel {
    public override string Title => Localizer.Get("PasswordTitle");

    public string DiskName => Path.GetFileName(path);

    [ObservableProperty]
    public partial string Password { get; set; } = "";

    public VirtualDisk? Disk { get; private set; }

    [RelayCommand]
    private async Task AcceptAsync() {
        Error = "";
        try {
            Disk = await open(Password);
            CloseAccepted();
        } catch (InvalidPasswordException e) {
            Password = "";
            Error = ErrorMessages.Describe(e);
        } catch (Exception e) when (ErrorMessages.IsExpected(e)) {
            // Another password would not help, but the user should know what is wrong.
            Error = ErrorMessages.Describe(e);
        }
    }
}
