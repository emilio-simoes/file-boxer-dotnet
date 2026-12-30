using Avalonia;
using Avalonia.Headless;
using FileBoxer.Desktop.Tests;

[assembly: AvaloniaTestApplication(typeof(TestApplication))]

namespace FileBoxer.Desktop.Tests;

/// <summary>Runs the real application without a screen, but with real drawing.</summary>
public static class TestApplication {
    public static AppBuilder BuildAvaloniaApp() {
        return AppBuilder.Configure<App>()
            .UseSkia()
            .WithInterFont()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
    }
}
