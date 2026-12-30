using FileBoxer.FileSystem;
using FileBoxer.Security;

namespace FileBoxer.Tests;

/// <summary>Gives each test its own directory and helps to create disks in it.</summary>
public abstract class DiskTest {
    protected const string Password = "p4ssword-çã";

    protected string Folder { get; private set; } = "";

    protected string DiskFile => Path.Combine(Folder, "test.fbox");

    protected ManualTimeProvider Clock { get; private set; } = new();

    [SetUp]
    public void CreateFolder() {
        Folder = Directory.CreateTempSubdirectory("fileboxer-tests-").FullName;
        Clock = new ManualTimeProvider();
    }

    [TearDown]
    public void DeleteFolder() {
        Directory.Delete(Folder, true);
    }

    protected VirtualDiskOptions Options(EncryptionType encryption = EncryptionType.None,
        CompressionType compression = CompressionType.None) {
        return new VirtualDiskOptions {
            Compression = compression,
            Encryption = encryption,
            Password = encryption == EncryptionType.None ? null : Password,
            KeyDerivationIterations = KeySlot.MinimumIterations,
            Owner = "me",
            TimeProvider = Clock
        };
    }

    protected VirtualDisk CreateDisk(VirtualDiskOptions? options = null) {
        return VirtualDisk.Create(DiskFile, options ?? Options());
    }

    protected VirtualDisk OpenDisk(bool readOnly = false, string? password = Password) {
        return VirtualDisk.Open(DiskFile, password, readOnly, Clock);
    }

    protected string CreateHostFile(string relativePath, byte[]? content = null) {
        string path = Path.Combine(Folder, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, content ?? [1, 2, 3]);
        return path;
    }

    /// <summary>Creates data that cannot be compressed, always the same for the same seed.</summary>
    protected static byte[] RandomBytes(int length, int seed = 1) {
        byte[] data = new byte[length];
        new Random(seed).NextBytes(data);
        return data;
    }

    protected static IEnumerable<string> Paths(IEnumerable<VirtualEntry> entries) {
        return entries.Select(entry => entry.Path.Value);
    }

    protected static void AssertHealthy(VirtualDisk disk) {
        Assert.That(disk.Maintenance.Verify().DamagedFiles, Is.Empty);
    }
}

public sealed class ManualTimeProvider : TimeProvider {
    public DateTimeOffset Now { get; set; } = new(2024, 5, 1, 12, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() {
        return Now;
    }
}
