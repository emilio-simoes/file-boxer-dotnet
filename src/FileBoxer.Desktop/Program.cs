using Avalonia;

namespace FileBoxer.Desktop;

/// <summary>The entry point of the application.</summary>
internal static class Program {
    [STAThread]
    public static int Main(string[] arguments) {
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(arguments);
    }

    // The visual designers of the development environments look for this method.
    public static AppBuilder BuildAvaloniaApp() {
        return AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont().LogToTrace();
    }
}
