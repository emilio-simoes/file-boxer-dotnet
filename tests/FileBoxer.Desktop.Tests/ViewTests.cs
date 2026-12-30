using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using FileBoxer.Desktop.Services;
using FileBoxer.Desktop.ViewModels.Dialogs;
using FileBoxer.Desktop.Views;

namespace FileBoxer.Desktop.Tests;

public class ViewTests : DesktopTest {
    private static readonly string? ScreenshotFolder = Environment.GetEnvironmentVariable("FILEBOXER_SCREENSHOTS");

    /// <summary>Draws a window, which fails if a view is wrong. The images are only saved when a folder is given.</summary>
    private static void Draw(Window window, string name) {
        Dispatcher.UIThread.RunJobs();
        using WriteableBitmap? frame = window.CaptureRenderedFrame();
        Assert.That(frame, Is.Not.Null);
        if (ScreenshotFolder is not null) {
            frame!.Save(Path.Combine(ScreenshotFolder, name + ".png"), new PngBitmapEncoderOptions());
        }
    }

    [AvaloniaTest]
    public async Task Main_window_in_every_mode() {
        MainWindow window = new(Settings) { DataContext = Main };
        window.Show();
        Draw(window, "welcome");
        await OpenSampleAsync();
        Settings.Update(current => current with { ShowHidden = true });
        Select("notes.txt", "Photos");
        foreach (ViewMode mode in Enum.GetValues<ViewMode>()) {
            Main.SetViewModeCommand.Execute(mode);
            Draw(window, $"main-{mode}");
        }

        Settings.Update(current => current with { DebugMode = true, Language = "pt-PT", ViewMode = ViewMode.Details });
        Application.Current!.RequestedThemeVariant = ThemeVariant.Dark;
        Draw(window, "main-dark-pt");
        Application.Current.RequestedThemeVariant = ThemeVariant.Default;
        window.DataContext = null;
        window.Close();
    }

    [AvaloniaTest]
    public async Task Every_dialog([Values("en-GB", "pt-PT", "fr-FR", "es-ES")] string language) {
        await OpenSampleAsync();
        Settings.Update(current => current with { Language = language });
        NewDiskViewModel wizard = new(Dialogs, false) { Location = DiskFile + "2", IsEncrypted = true, Password = "a", Confirmation = "a" };
        SearchViewModel search = new(Disk, Dialogs, "/") { FilterBySize = true, FirstSize = "1", FilterByDate = true };
        await search.SearchCommand.ExecuteAsync(null);
        (string Name, DialogViewModel Dialog)[] dialogs = [
            ("about", new AboutViewModel()),
            ("password", new PasswordViewModel(DiskFile, _ => throw new InvalidPasswordException("x", false))),
            ("change-password", new ChangePasswordViewModel(Disk.Disk)),
            ("disk-properties", new DiskPropertiesViewModel(Disk.Disk, Dialogs)),
            ("file-properties", new EntryPropertiesViewModel(Disk.Disk, Disk.Entries[^1])),
            ("folder-properties", new EntryPropertiesViewModel(Disk.Disk, Disk.Entries[0])),
            ("error-report", new ErrorReportViewModel("Something broke", new InvalidOperationException("Something broke").ToString(), _ => "")),
            ("input", new InputViewModel("Title", "Label", "Value")),
            ("message", new MessageViewModel("Title", "Do you want to do it?", MessageKind.Question)),
            ("wizard-1", wizard),
            ("advanced", new NewDiskViewModel(Dialogs, true)),
            ("options", new OptionsViewModel(Settings, Dialogs, Association)),
            ("search", search),
            ("select-folder", new SelectFolderViewModel(Disk.Disk, Dialogs, "Title", "/Photos/2024", false))
        ];

        foreach ((string name, DialogViewModel dialog) in dialogs) {
            DialogWindow window = new(dialog);
            window.Show();
            Draw(window, $"{language}-{name}");
            if (dialog == wizard) {
                await wizard.NextCommand.ExecuteAsync(null);
                Draw(window, $"{language}-wizard-2");
                await wizard.NextCommand.ExecuteAsync(null);
                Draw(window, $"{language}-wizard-3");
            }

            window.Close();
        }
    }
}
