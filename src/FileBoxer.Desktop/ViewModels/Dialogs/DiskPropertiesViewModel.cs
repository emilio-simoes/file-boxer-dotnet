using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FileBoxer.Desktop.Localization;
using FileBoxer.Desktop.Services;

namespace FileBoxer.Desktop.ViewModels.Dialogs;

/// <summary>Shows the properties of a disk, and changes its label and password.</summary>
internal sealed partial class DiskPropertiesViewModel : DialogViewModel {
    private readonly VirtualDisk _disk;
    private readonly IDialogService _dialogs;
    private readonly VirtualDiskInfo _info;

    public DiskPropertiesViewModel(VirtualDisk disk, IDialogService dialogs) {
        _disk = disk;
        _dialogs = dialogs;
        _info = disk.Info;
        Label = _info.Label;
    }

    public override string Title => Localizer.Get("PropertiesOf", _info.Label);

    public bool CanEdit => !_disk.IsReadOnly;

    public bool CanChangePassword => CanEdit && _info.IsEncrypted;

    [ObservableProperty]
    public partial string Label { get; set; }

    public string Owner => _info.Owner;

    public string Location => _info.Location;

    public string Created => Formatting.Date(_info.CreatedOn);

    public string Used => Formatting.ExactSize(_info.UsedSpace);

    public string Free => Formatting.ExactSize(_info.FreeSpace);

    public string Total => Formatting.ExactSize(_info.MaximumLength);

    public string ClusterSize => Formatting.Size((long)_info.ClusterSize);

    public string Compression => Describe(_info.Compression, _info.IsCompressed);

    public string Encryption => Describe(_info.Encryption, _info.IsEncrypted);

    public string Fragmentation => _info.Fragmentation.ToString("P0", Localizer.Instance.Culture);

    /// <summary>Gets the part of the disk that is in use, from 0 to 1.</summary>
    public double UsedFraction => Math.Clamp((double)_info.UsedSpace / _info.MaximumLength, 0, 1);

    public string UsedPercentage => UsedFraction.ToString("P0", Localizer.Instance.Culture);

    [RelayCommand]
    private async Task ChangePasswordAsync() {
        ChangePasswordViewModel dialog = new(_disk);
        await _dialogs.ShowAsync(dialog);
        if (dialog.IsAccepted) {
            await _dialogs.ShowMessageAsync(dialog.Title, Localizer.Get("PasswordChanged"));
        }
    }

    [RelayCommand]
    private void Accept() {
        if (!CanEdit || Label == _info.Label) {
            Close();
            return;
        }

        try {
            _disk.SetLabel(Label.Trim());
            CloseAccepted();
        } catch (Exception e) when (ErrorMessages.IsExpected(e)) {
            Error = ErrorMessages.Describe(e);
        }
    }

    private static string Describe<T>(T algorithm, bool isUsed) where T : struct, Enum {
        return isUsed ? $"{Localizer.Get("Yes")} ({algorithm})" : Localizer.Get("No");
    }
}
