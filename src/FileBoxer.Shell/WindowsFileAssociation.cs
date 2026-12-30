using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32;

namespace FileBoxer.Shell;

/// <summary>Registers the application in the part of the registry that belongs to the current user, so no elevation is needed.</summary>
[SupportedOSPlatform("windows")]
internal sealed partial class WindowsFileAssociation : IFileAssociation {
    private const string Classes = @"Software\Classes";
    private const string Extension = ".fbox";
    private const string ProgramId = "FileBoxer.VirtualDisk";
    private const int AssociationsChanged = 0x08000000;

    public bool IsSupported => true;

    public bool IsAssociated {
        get {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey($@"{Classes}\{Extension}");
            return key?.GetValue(null) as string == ProgramId;
        }
    }

    public void Associate(string applicationPath) {
        ArgumentException.ThrowIfNullOrEmpty(applicationPath);
        SetDefaultValue($@"{Classes}\{ProgramId}", "FileBoxer virtual disk");
        SetDefaultValue($@"{Classes}\{ProgramId}\DefaultIcon", $"\"{applicationPath}\",0");
        SetDefaultValue($@"{Classes}\{ProgramId}\shell\open\command", $"\"{applicationPath}\" \"%1\"");
        SetDefaultValue($@"{Classes}\{Extension}", ProgramId);
        NotifyShell(AssociationsChanged, 0, 0, 0);
    }

    public void Dissociate() {
        if (IsAssociated) {
            Registry.CurrentUser.DeleteSubKeyTree($@"{Classes}\{Extension}", false);
        }

        Registry.CurrentUser.DeleteSubKeyTree($@"{Classes}\{ProgramId}", false);
        NotifyShell(AssociationsChanged, 0, 0, 0);
    }

    private static void SetDefaultValue(string path, string value) {
        using RegistryKey key = Registry.CurrentUser.CreateSubKey(path);
        key.SetValue(null, value);
    }

    [LibraryImport("shell32.dll", EntryPoint = "SHChangeNotify")]
    private static partial void NotifyShell(int eventId, uint flags, nint item1, nint item2);
}
