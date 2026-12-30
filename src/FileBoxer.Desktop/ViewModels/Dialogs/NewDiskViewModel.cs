using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FileBoxer.Desktop.Localization;
using FileBoxer.Desktop.Services;

namespace FileBoxer.Desktop.ViewModels.Dialogs;

internal enum NewDiskPage {
    Location,
    Security,
    Options,
    Finished
}

/// <summary>Creates a disk, either step by step or with everything in a single form.</summary>
internal sealed partial class NewDiskViewModel : DialogViewModel {
    private readonly IDialogService _dialogs;
    private readonly int _iterations;

    public NewDiskViewModel(IDialogService dialogs, bool isAdvanced, int? keyDerivationIterations = null) {
        _dialogs = dialogs;
        _iterations = keyDerivationIterations ?? new VirtualDiskOptions().KeyDerivationIterations;
        IsAdvanced = isAdvanced;
        Encryption = Encryptions[0];
        Compression = Compressions[0];
        ClusterSize = ClusterSizes.First(choice => choice.Value == FileBoxer.ClusterSize.Default);
        MaximumSize = MaximumSizes[2];
    }

    public override string Title => Localizer.Get("NewDiskTitle");

    public IReadOnlyList<Choice<EncryptionType>> Encryptions { get; } = [
        new(EncryptionType.Aes256Gcm, "AES-256-GCM"), new(EncryptionType.ChaCha20Poly1305, "ChaCha20-Poly1305")
    ];

    public IReadOnlyList<Choice<CompressionType>> Compressions { get; } = [
        new(CompressionType.Zstandard, "Zstandard"), new(CompressionType.Brotli, "Brotli")
    ];

    public IReadOnlyList<Choice<ClusterSize>> ClusterSizes { get; } =
        [.. Enum.GetValues<ClusterSize>().Order().Select(size => new Choice<ClusterSize>(size, Formatting.Size((long)size)))];

    /// <summary>Gets the usual sizes. The last one, without a value, lets the user write another.</summary>
    public IReadOnlyList<Choice<long?>> MaximumSizes { get; } = [
        new(700L << 20, Localizer.Get("SizeCd", Formatting.Size(700L << 20))),
        new(1L << 30, Formatting.Size(1L << 30)),
        new(2L << 30, Localizer.Get("SizeDefault", Formatting.Size(2L << 30))),
        new(4300L << 20, Localizer.Get("SizeDvd", Formatting.Size(4300L << 20))),
        new(16L << 30, Formatting.Size(16L << 30)),
        new(null, Localizer.Get("SizeCustom"))
    ];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsWizard))]
    public partial bool IsAdvanced { get; set; }

    public bool IsWizard => !IsAdvanced;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLocationPage), nameof(IsSecurityPage), nameof(IsOptionsPage), nameof(IsFinishedPage), nameof(AcceptText))]
    [NotifyCanExecuteChangedFor(nameof(PreviousCommand))]
    public partial NewDiskPage Page { get; private set; }

    public bool IsLocationPage => Page == NewDiskPage.Location;

    public bool IsSecurityPage => Page == NewDiskPage.Security;

    public bool IsOptionsPage => Page == NewDiskPage.Options;

    public bool IsFinishedPage => Page == NewDiskPage.Finished;

    public string AcceptText => Localizer.Get(Page switch {
        NewDiskPage.Options  => "Create",
        NewDiskPage.Finished => "Finish",
        _                    => "Next"
    });

    [ObservableProperty]
    public partial string Location { get; set; } = "";

    [ObservableProperty]
    public partial string Label { get; set; } = "";

    [ObservableProperty]
    public partial string Owner { get; set; } = Environment.UserName;

    [ObservableProperty]
    public partial bool IsEncrypted { get; set; }

    [ObservableProperty]
    public partial Choice<EncryptionType> Encryption { get; set; }

    [ObservableProperty]
    public partial string Password { get; set; } = "";

    [ObservableProperty]
    public partial string Confirmation { get; set; } = "";

    [ObservableProperty]
    public partial bool IsCompressed { get; set; } = true;

    [ObservableProperty]
    public partial Choice<CompressionType> Compression { get; set; }

    [ObservableProperty]
    public partial Choice<ClusterSize> ClusterSize { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCustomSize))]
    public partial Choice<long?> MaximumSize { get; set; }

    public bool IsCustomSize => MaximumSize.Value is null;

    [ObservableProperty]
    public partial string CustomSize { get; set; } = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(NextCommand), nameof(CreateCommand), nameof(PreviousCommand))]
    public partial bool IsCreating { get; private set; }

    private bool IsIdle => !IsCreating;

    private bool CanGoBack => IsIdle && Page is NewDiskPage.Security or NewDiskPage.Options;

    /// <summary>Gets the new disk, already open.</summary>
    public VirtualDisk? Disk { get; private set; }

    [RelayCommand]
    private async Task BrowseAsync() {
        string suggestion = Localizer.Get("NewDiskFileName") + VirtualDisk.FileExtension;
        if (await _dialogs.PickNewFileAsync(Localizer.Get("NewDiskTitle"), FileKind.VirtualDisk, suggestion) is { } path) {
            Location = Path.HasExtension(path) ? path : path + VirtualDisk.FileExtension;
            if (Label.Length == 0) {
                Label = Path.GetFileNameWithoutExtension(path);
            }
        }
    }

    [RelayCommand]
    private void UseAdvancedMode() {
        IsAdvanced = true;
        Error = "";
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void UseWizard() {
        Page = NewDiskPage.Location;
        IsAdvanced = false;
        Error = "";
    }

    [RelayCommand(CanExecute = nameof(CanGoBack))]
    private void Previous() {
        Error = "";
        Page--;
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task NextAsync() {
        switch (Page) {
            case NewDiskPage.Finished:
                CloseAccepted();
                break;
            case NewDiskPage.Options:
                if (await TryCreateAsync()) {
                    Page = NewDiskPage.Finished;
                }

                break;
            default:
                Error = Page == NewDiskPage.Location ? ValidateLocation() : ValidateSecurity();
                if (Error.Length == 0) {
                    Page++;
                }

                break;
        }
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task CreateAsync() {
        if (await TryCreateAsync()) {
            CloseAccepted();
        }
    }

    private string ValidateLocation() {
        if (string.IsNullOrWhiteSpace(Location)) {
            return Localizer.Get("ErrorLocationMissing");
        }

        try {
            return Directory.Exists(Path.GetDirectoryName(Path.GetFullPath(Location))) ? "" : Localizer.Get("ErrorFolderMissing");
        } catch (ArgumentException) {
            return Localizer.Get("ErrorFolderMissing");
        }
    }

    private string ValidateSecurity() {
        if (!IsEncrypted) {
            return "";
        }

        if (Password.Length == 0) {
            return Localizer.Get("ErrorPasswordMissing");
        }

        return Password == Confirmation ? "" : Localizer.Get("ErrorPasswordsDiffer");
    }

    private string ValidateOptions(out long maximumLength) {
        if (MaximumSize.Value is { } value) {
            maximumLength = value;
            return "";
        }

        return ByteSize.TryParse(Formatting.ToInvariantSize(CustomSize), out maximumLength) && maximumLength >= VirtualDiskOptions.MinimumMaximumLength ?
            "" :
            Localizer.Get("ErrorInvalidSize", Formatting.Size(VirtualDiskOptions.MinimumMaximumLength));
    }

    private async Task<bool> TryCreateAsync() {
        string[] errors = [ValidateLocation(), ValidateSecurity(), ValidateOptions(out long maximumLength)];
        Error = errors.FirstOrDefault(error => error.Length > 0) ?? "";
        if (Error.Length > 0) {
            return false;
        }

        VirtualDiskOptions options = new() {
            Label = string.IsNullOrWhiteSpace(Label) ? null : Label.Trim(),
            Owner = Owner.Trim(),
            ClusterSize = ClusterSize.Value,
            MaximumLength = maximumLength,
            Compression = IsCompressed ? Compression.Value : CompressionType.None,
            Encryption = IsEncrypted ? Encryption.Value : EncryptionType.None,
            Password = IsEncrypted ? Password : null,
            KeyDerivationIterations = _iterations
        };

        IsCreating = true;
        try {
            Disk = await CreateDiskAsync(Location, options);
            return Disk is not null;
        } catch (Exception e) when (ErrorMessages.IsExpected(e)) {
            Error = ErrorMessages.Describe(e);
            return false;
        } finally {
            IsCreating = false;
        }
    }

    private async Task<VirtualDisk?> CreateDiskAsync(string path, VirtualDiskOptions options) {
        try {
            return await Task.Run(() => VirtualDisk.Create(path, options));
        } catch (HostFileExistsException e) {
            string question = ErrorMessages.Describe(e) + " " + Localizer.Get("ConfirmReplace");
            return await _dialogs.ConfirmAsync(Title, question) ?
                await Task.Run(() => VirtualDisk.Create(path, options with { Overwrite = true })) :
                null;
        }
    }
}
