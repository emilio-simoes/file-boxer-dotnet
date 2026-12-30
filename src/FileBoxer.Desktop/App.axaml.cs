using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using FileBoxer.Desktop.Localization;
using FileBoxer.Desktop.Services;
using FileBoxer.Desktop.ViewModels;
using FileBoxer.Desktop.Views;
using FileBoxer.Shell;

namespace FileBoxer.Desktop;

/// <summary>Puts the parts of the application together.</summary>
internal sealed class App : Application {
    public override void Initialize() {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted() {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop) {
            Start(desktop);
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static void Start(IClassicDesktopStyleApplicationLifetime desktop) {
        JsonSettingsStore settings = new(Path.Combine(AppSettings.DefaultFolder, "settings.json"));
        Localizer.Instance.SetLanguage(settings.Current.Language);

        ActivityLog log = new(TimeProvider.System);
        MainWindow window = new(settings);
        DialogService dialogs = new(window);
        MainViewModel main = new(dialogs, settings, FileAssociation.Current, log);
        window.DataContext = main;
        desktop.MainWindow = window;

        ErrorReporter reporter = new(dialogs, settings, log, TimeProvider.System);
        Dispatcher.UIThread.UnhandledException += (_, e) => {
            e.Handled = true;
            _ = reporter.HandleAsync(e.Exception);
        };

        window.Opened += async (_, _) => {
            foreach (string path in (desktop.Args ?? []).Where(argument => !argument.StartsWith('-'))) {
                await main.OpenAsync(path);
            }
        };
    }
}
