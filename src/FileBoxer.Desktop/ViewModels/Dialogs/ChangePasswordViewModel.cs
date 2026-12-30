using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FileBoxer.Desktop.Localization;

namespace FileBoxer.Desktop.ViewModels.Dialogs;

/// <summary>Changes the password of an encrypted disk.</summary>
internal sealed partial class ChangePasswordViewModel(VirtualDisk disk) : DialogViewModel {
    public override string Title => Localizer.Get("ChangePassword");

    [ObservableProperty]
    public partial string CurrentPassword { get; set; } = "";

    [ObservableProperty]
    public partial string NewPassword { get; set; } = "";

    [ObservableProperty]
    public partial string Confirmation { get; set; } = "";

    [RelayCommand]
    private async Task AcceptAsync() {
        if (NewPassword.Length == 0) {
            Error = Localizer.Get("ErrorPasswordMissing");
            return;
        }

        if (NewPassword != Confirmation) {
            Error = Localizer.Get("ErrorPasswordsDiffer");
            return;
        }

        Error = "";
        try {
            // Deriving the keys is slow on purpose.
            await Task.Run(() => disk.ChangePassword(CurrentPassword, NewPassword));
            CloseAccepted();
        } catch (Exception e) when (ErrorMessages.IsExpected(e)) {
            Error = ErrorMessages.Describe(e);
        }
    }
}
