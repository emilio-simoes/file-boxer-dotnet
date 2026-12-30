using FileBoxer.Desktop.Localization;
using FileBoxer.Desktop.Services;
using FileBoxer.Desktop.ViewModels;
using FileBoxer.FileSystem;

namespace FileBoxer.Desktop.Tests;

/// <summary>Prepares a main view model and a disk with some files.</summary>
public abstract class DesktopTest {
    internal const int FastIterations = 210_000;

    internal string Folder { get; private set; } = "";

    internal string DiskFile => Path.Combine(Folder, "sample.fbox");

    internal FakeDialogs Dialogs { get; private set; } = null!;

    internal FakeSettings Settings { get; private set; } = null!;

    internal FakeAssociation Association { get; private set; } = null!;

    internal MainViewModel Main { get; private set; } = null!;

    internal DiskViewModel Disk => Main.ActiveDisk!;

    internal IVirtualFileSystem Files => Disk.Disk.Files;

    [SetUp]
    public void CreateMain() {
        Folder = Directory.CreateTempSubdirectory("fileboxer-desktop-").FullName;
        Dialogs = new FakeDialogs();
        Settings = new FakeSettings();
        Association = new FakeAssociation();
        Localizer.Instance.SetLanguage("en-GB");
        Main = new MainViewModel(Dialogs, Settings, Association, new ActivityLog(TimeProvider.System));
    }

    [TearDown]
    public async Task DeleteFolder() {
        await Main.ShutdownAsync();
        Localizer.Instance.SetLanguage("en-GB");
        Directory.Delete(Folder, true);
    }

    internal void CreateDiskFile(string? path = null, string? password = null) {
        using VirtualDisk disk = VirtualDisk.Create(path ?? DiskFile, new VirtualDiskOptions {
            Label = Path.GetFileNameWithoutExtension(path ?? "Sample.fbox"),
            Owner = "me",
            Encryption = password is null ? EncryptionType.None : EncryptionType.Aes256Gcm,
            Password = password,
            KeyDerivationIterations = FastIterations
        });

        disk.Files.CreateDirectory("/Music");
        disk.Files.WriteAllBytes("/Photos/beach.jpg", new byte[300_000]);
        disk.Files.WriteAllBytes("/Photos/2024/snow.png", new byte[2000]);
        disk.Files.WriteAllText("/notes.txt", "Remember the milk");
        disk.Files.WriteAllBytes("/song.mp3", new byte[4_000_000]);
        disk.Files.WriteAllText("/secret.txt", "hidden");
        disk.Files.SetAttributes("/secret.txt", EntryAttributes.Hidden);
    }

    internal async Task OpenSampleAsync() {
        CreateDiskFile();
        await Main.OpenAsync(DiskFile);
    }

    internal string CreateHostFile(string name, string content = "host") {
        string path = Path.Combine(Folder, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    /// <summary>Selects entries of the current directory by name.</summary>
    internal void Select(params string[] names) {
        Disk.Selection.Clear();
        foreach (string name in names) {
            Disk.Selection.Add(Disk.Entries.Single(entry => entry.Name == name));
        }

        Disk.OnSelectionChanged();
    }

    internal string[] Names() {
        return [.. Disk.Entries.Select(entry => entry.Name)];
    }
}
