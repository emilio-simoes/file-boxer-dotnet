using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FileBoxer.Desktop.Localization;
using FileBoxer.Desktop.Services;
using FileBoxer.Shell;

namespace FileBoxer.Desktop.ViewModels.Dialogs;

/// <summary>Changes the settings of the application.</summary>
internal sealed partial class OptionsViewModel : DialogViewModel {
    private readonly ISettingsStore _settings;
    private readonly IDialogService _dialogs;
    private readonly IFileAssociation _association;

    public OptionsViewModel(ISettingsStore settings, IDialogService dialogs, IFileAssociation association) {
        _settings = settings;
        _dialogs = dialogs;
        _association = association;
        Languages = [
            new Choice<string?>(null, Localizer.Get("SystemLanguage")),
            .. Localizer.Languages.Select(language => new Choice<string?>(language.Name, Capitalise(language.NativeName)))
        ];

        IsAssociated = association.IsAssociated;
        Load(settings.Current);
    }

    public override string Title => Localizer.Get("Options");

    public IReadOnlyList<Choice<string?>> Languages { get; }

    [ObservableProperty]
    public partial Choice<string?> Language { get; set; } = null!;

    [ObservableProperty]
    public partial bool ShowHidden { get; set; }

    [ObservableProperty]
    public partial bool DoubleClickShowsProperties { get; set; }

    [ObservableProperty]
    public partial bool DebugMode { get; set; }

    [ObservableProperty]
    public partial bool SaveLogOnExit { get; set; }

    [ObservableProperty]
    public partial string LogFolder { get; set; } = "";

    [ObservableProperty]
    public partial bool AdvancedMode { get; set; }

    [ObservableProperty]
    public partial bool OfferErrorReports { get; set; }

    [ObservableProperty]
    public partial bool IsAssociated { get; set; }

    public bool CanAssociate => _association.IsSupported;

    [RelayCommand]
    private async Task BrowseAsync() {
        LogFolder = await _dialogs.PickFolderAsync(Localizer.Get("LogFolder")) ?? LogFolder;
    }

    [RelayCommand]
    private async Task RestoreDefaultsAsync() {
        if (await _dialogs.ConfirmAsync(Localizer.Get("RestoreDefaults"), Localizer.Get("ConfirmRestoreDefaults"))) {
            Load(new AppSettings());
        }
    }

    [RelayCommand]
    private async Task AcceptAsync() {
        if (string.IsNullOrWhiteSpace(LogFolder)) {
            Error = Localizer.Get("ErrorFolderMissing");
            return;
        }

        try {
            if (IsAssociated != _association.IsAssociated) {
                if (IsAssociated) {
                    _association.Associate(Environment.ProcessPath!);
                } else {
                    _association.Dissociate();
                }
            }
        } catch (Exception e) when (ErrorMessages.IsExpected(e)) {
            await _dialogs.ShowErrorAsync(e);
        }

        _settings.Update(current => current with {
            Language = Language.Value,
            ShowHidden = ShowHidden,
            DoubleClickShowsProperties = DoubleClickShowsProperties,
            DebugMode = DebugMode,
            SaveLogOnExit = SaveLogOnExit,
            LogFolder = LogFolder,
            AdvancedMode = AdvancedMode,
            OfferErrorReports = OfferErrorReports
        });

        CloseAccepted();
    }

    private static string Capitalise(string text) {
        return char.ToUpper(text[0], Localizer.Instance.Culture) + text[1..];
    }

    private void Load(AppSettings settings) {
        Language = Languages.FirstOrDefault(choice => choice.Value == settings.Language) ?? Languages[0];
        ShowHidden = settings.ShowHidden;
        DoubleClickShowsProperties = settings.DoubleClickShowsProperties;
        DebugMode = settings.DebugMode;
        SaveLogOnExit = settings.SaveLogOnExit;
        LogFolder = settings.LogFolder;
        AdvancedMode = settings.AdvancedMode;
        OfferErrorReports = settings.OfferErrorReports;
    }
}
