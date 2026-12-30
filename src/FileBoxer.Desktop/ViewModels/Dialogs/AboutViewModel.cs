using System.Reflection;
using System.Runtime.InteropServices;
using FileBoxer.Desktop.Localization;

namespace FileBoxer.Desktop.ViewModels.Dialogs;

/// <summary>Shows information about the application.</summary>
internal sealed class AboutViewModel : DialogViewModel {
    public override string Title => Localizer.Get("About");

    public string Version { get; } = Localizer.Get("Version", GetVersion(typeof(AboutViewModel)));

    public string LibraryVersion { get; } = Localizer.Get("LibraryVersion", GetVersion(typeof(VirtualDisk)));

    public string Author { get; } = Localizer.Get("Author", typeof(AboutViewModel).Assembly.GetCustomAttribute<AssemblyCompanyAttribute>()?.Company);

    public string Runtime { get; } = RuntimeInformation.FrameworkDescription;

    private static string GetVersion(Type type) {
        return type.Assembly.GetName().Version?.ToString(3) ?? "";
    }
}
