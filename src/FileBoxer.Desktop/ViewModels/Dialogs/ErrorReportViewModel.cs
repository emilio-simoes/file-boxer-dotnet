using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FileBoxer.Desktop.Localization;

namespace FileBoxer.Desktop.ViewModels.Dialogs;

/// <summary>Offers to save a report about a mistake in the application. Nothing is sent anywhere.</summary>
internal sealed partial class ErrorReportViewModel(string message, string details, Func<string, string> save) : DialogViewModel {
    public override string Title => Localizer.Get("ErrorReport");

    public override bool CanResize => true;

    public string Message => message;

    public string Details => details;

    [ObservableProperty]
    public partial string Comments { get; set; } = "";

    [ObservableProperty]
    public partial bool DoNotAskAgain { get; set; }

    /// <summary>Gets the path of the report, after it is saved.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    [NotifyPropertyChangedFor(nameof(IsSaved))]
    public partial string? SavedPath { get; private set; }

    public bool IsSaved => SavedPath is not null;

    private bool CanSave => SavedPath is null;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private void Save() {
        try {
            SavedPath = save(Comments);
        } catch (Exception e) when (ErrorMessages.IsExpected(e)) {
            Error = ErrorMessages.Describe(e);
        }
    }
}
