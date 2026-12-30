using System.Runtime.InteropServices;
using FileBoxer.Desktop.ViewModels.Dialogs;

namespace FileBoxer.Desktop.Services;

/// <summary>Handles mistakes in the application. Reports are saved as files, so the user decides what to do with them.</summary>
internal sealed class ErrorReporter(IDialogService dialogs, ISettingsStore settings, ActivityLog log, TimeProvider timeProvider) {
    private bool _isShowing;

    public async Task HandleAsync(Exception exception) {
        log.Add(exception);
        // One mistake can cause others, such as when drawing the same control again and again.
        if (_isShowing || !settings.Current.OfferErrorReports) {
            return;
        }

        _isShowing = true;
        try {
            string details = CreateDetails(exception);
            ErrorReportViewModel dialog = new(exception.Message, details,
                comments => TextReport.Save(settings.Current.LogFolder, "error", timeProvider, comments + Environment.NewLine + details));
            await dialogs.ShowAsync(dialog);
            if (dialog.DoNotAskAgain) {
                settings.Update(current => current with { OfferErrorReports = false });
            }
        } finally {
            _isShowing = false;
        }
    }

    private static string CreateDetails(Exception exception) {
        return $"""
            FileBoxer {typeof(ErrorReporter).Assembly.GetName().Version}
            {RuntimeInformation.OSDescription}
            {RuntimeInformation.FrameworkDescription}

            {exception}
            """;
    }
}
