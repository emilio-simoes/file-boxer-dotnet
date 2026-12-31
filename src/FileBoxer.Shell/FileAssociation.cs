namespace FileBoxer.Shell;

/// <summary>Makes the operating system open virtual disks with the FileBoxer application. It only affects the current user.</summary>
public interface IFileAssociation {
    /// <summary>Gets a value indicating whether the association can be changed here.</summary>
    bool IsSupported { get; }

    /// <summary>Gets a value indicating whether virtual disks are currently opened with FileBoxer.</summary>
    bool IsAssociated { get; }

    /// <summary>Opens virtual disks with an application from now on.</summary>
    /// <param name="applicationPath">The full path of the application, which receives the path of the disk as an argument.</param>
    void Associate(string applicationPath);

    /// <summary>Removes the association.</summary>
    void Dissociate();
}

/// <summary>Chooses the implementation for the current operating system.</summary>
public static class FileAssociation {
    /// <summary>The install packages put a file with this name next to the applications.</summary>
    internal const string PackageMarker = "installed-package";

    /// <summary>Gets the association for the current operating system.</summary>
    public static IFileAssociation Current { get; } = Create(AppContext.BaseDirectory);

    internal static IFileAssociation Create(string applicationFolder) {
        if (File.Exists(Path.Combine(applicationFolder, PackageMarker))) {
            return new PackagedFileAssociation();
        }

        if (OperatingSystem.IsWindows()) {
            return new WindowsFileAssociation();
        }

        if (OperatingSystem.IsLinux()) {
            string data = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify);
            string configuration = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify);
            return new LinuxFileAssociation(data, configuration, LinuxFileAssociation.RunTool);
        }

        return new UnsupportedFileAssociation();
    }

    /// <summary>The package declares the association, and removes it when it is uninstalled.</summary>
    private sealed class PackagedFileAssociation : IFileAssociation {
        private const string Explanation = "The association belongs to the install package of FileBoxer, and is removed with it.";

        public bool IsSupported => false;

        public bool IsAssociated => true;

        public void Associate(string applicationPath) {
            throw new PlatformNotSupportedException(Explanation);
        }

        public void Dissociate() {
            throw new PlatformNotSupportedException(Explanation);
        }
    }

    /// <summary>On macOS, associations are declared in the application bundle and cannot be changed by the application.</summary>
    private sealed class UnsupportedFileAssociation : IFileAssociation {
        public bool IsSupported => false;

        public bool IsAssociated => false;

        public void Associate(string applicationPath) {
            throw new PlatformNotSupportedException("File associations cannot be changed on this operating system.");
        }

        public void Dissociate() {
            throw new PlatformNotSupportedException("File associations cannot be changed on this operating system.");
        }
    }
}
