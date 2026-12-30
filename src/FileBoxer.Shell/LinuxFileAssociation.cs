using System.ComponentModel;
using System.Diagnostics;

namespace FileBoxer.Shell;

/// <summary>Follows the freedesktop.org standards, which all the common desktops use.</summary>
internal sealed class LinuxFileAssociation(string dataFolder, string configurationFolder, Action<string, string[]> runTool)
    : IFileAssociation {
    private const string MimeType = "application/x-fileboxer-disk";
    private const string DesktopFileName = "fileboxer.desktop";

    private const string MimeDefinition = $"""
        <?xml version="1.0" encoding="UTF-8"?>
        <mime-info xmlns="http://www.freedesktop.org/standards/shared-mime-info">
          <mime-type type="{MimeType}">
            <comment>FileBoxer virtual disk</comment>
            <comment xml:lang="es">Disco virtual de FileBoxer</comment>
            <comment xml:lang="fr">Disque virtuel FileBoxer</comment>
            <comment xml:lang="pt">Disco virtual do FileBoxer</comment>
            <glob pattern="*.fbox"/>
          </mime-type>
        </mime-info>

        """;

    private string DesktopFile => Path.Combine(dataFolder, "applications", DesktopFileName);

    private string MimeFile => Path.Combine(dataFolder, "mime", "packages", "fileboxer.xml");

    private string IconFile => Path.Combine(dataFolder, "icons", "hicolor", "scalable", "apps", "fileboxer.svg");

    private string DefaultsFile => Path.Combine(configurationFolder, "mimeapps.list");

    public bool IsSupported => true;

    public bool IsAssociated => File.Exists(DesktopFile) && File.Exists(MimeFile);

    public static void RunTool(string name, string[] arguments) {
        try {
            using Process? process = Process.Start(new ProcessStartInfo(name, arguments) {
                RedirectStandardError = true, RedirectStandardOutput = true
            });

            process?.WaitForExit(TimeSpan.FromSeconds(20));
        } catch (Win32Exception) {
            // The tools only refresh caches. Without them, the desktop notices the files later.
        }
    }

    public void Associate(string applicationPath) {
        ArgumentException.ThrowIfNullOrEmpty(applicationPath);
        Write(MimeFile, MimeDefinition);
        Write(DesktopFile, $"""
            [Desktop Entry]
            Type=Application
            Name=FileBoxer
            Comment=Keep files in a compressed and encrypted virtual disk
            Comment[es]=Guarde ficheros en un disco virtual comprimido y cifrado
            Comment[fr]=Conservez des fichiers dans un disque virtuel compressé et chiffré
            Comment[pt]=Guarde ficheiros num disco virtual comprimido e encriptado
            Exec={Quote(applicationPath)} %f
            Icon=fileboxer
            Terminal=false
            Categories=Utility;Archiving;
            MimeType={MimeType};

            """);

        string icon = Path.Combine(Path.GetDirectoryName(applicationPath)!, "fileboxer.svg");
        if (File.Exists(icon)) {
            Directory.CreateDirectory(Path.GetDirectoryName(IconFile)!);
            File.Copy(icon, IconFile, true);
        }

        Refresh();
        runTool("xdg-mime", ["default", DesktopFileName, MimeType]);
    }

    public void Dissociate() {
        foreach (string file in new[] { DesktopFile, MimeFile, IconFile }.Where(File.Exists)) {
            File.Delete(file);
        }

        RemoveDefault();
        Refresh();
    }

    private static void Write(string path, string content) {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    /// <summary>Quotes a path according to the desktop entry specification.</summary>
    private static string Quote(string path) {
        string argument = path.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("`", "\\`").Replace("$", "\\$").Replace("%", "%%");
        // The value of any key has one more level of escaping.
        return $"\"{argument.Replace("\\", "\\\\")}\"";
    }

    private void RemoveDefault() {
        if (!File.Exists(DefaultsFile)) {
            return;
        }

        string[] lines = File.ReadAllLines(DefaultsFile);
        string[] kept = [.. lines.Where(line => !line.StartsWith(MimeType + "=", StringComparison.Ordinal))];
        if (kept.Length != lines.Length) {
            File.WriteAllLines(DefaultsFile, kept);
        }
    }

    private void Refresh() {
        Directory.CreateDirectory(Path.GetDirectoryName(MimeFile)!);
        Directory.CreateDirectory(Path.GetDirectoryName(DesktopFile)!);
        runTool("update-mime-database", [Path.Combine(dataFolder, "mime")]);
        runTool("update-desktop-database", [Path.Combine(dataFolder, "applications")]);
    }
}
