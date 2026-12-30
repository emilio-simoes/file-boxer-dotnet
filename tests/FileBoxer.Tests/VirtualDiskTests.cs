using System.Text;
using FileBoxer.FileSystem;

namespace FileBoxer.Tests;

public class VirtualDiskTests : DiskTest {
    [Test]
    public void A_new_disk_has_the_requested_properties() {
        VirtualDiskOptions options = Options(EncryptionType.Aes256Gcm, CompressionType.Zstandard) with {
            Label = "Holiday", ClusterSize = ClusterSize.Large, MaximumLength = 1_000_000
        };

        using (CreateDisk(options)) { }

        using VirtualDisk disk = OpenDisk();
        VirtualDiskInfo info = disk.Info;
        Assert.Multiple(() => {
            Assert.That(info.Label, Is.EqualTo("Holiday"));
            Assert.That(info.Owner, Is.EqualTo("me"));
            Assert.That(info.Location, Is.EqualTo(DiskFile));
            Assert.That(info.ClusterSize, Is.EqualTo(ClusterSize.Large));
            Assert.That(info.Compression, Is.EqualTo(CompressionType.Zstandard));
            Assert.That(info.Encryption, Is.EqualTo(EncryptionType.Aes256Gcm));
            Assert.That(info.IsCompressed && info.IsEncrypted);
            Assert.That(info.MaximumLength, Is.EqualTo(1_000_000));
            Assert.That(info.CreatedOn, Is.EqualTo(Clock.Now));
            Assert.That(info.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(info.Length, Is.EqualTo(new FileInfo(DiskFile).Length));
            Assert.That(info.UsedSpace, Is.EqualTo(info.Length));
            Assert.That(info.FreeSpace, Is.EqualTo(info.MaximumLength - info.UsedSpace));
            Assert.That(info.Fragmentation, Is.Zero);
        });
    }

    [Test]
    public void The_file_name_is_the_default_label() {
        using VirtualDisk disk = CreateDisk();
        Assert.That(disk.Info.Label, Is.EqualTo("test"));
    }

    [Test]
    public void Creating_does_not_replace_a_file_unless_asked() {
        File.WriteAllText(DiskFile, "important");
        Assert.That(() => CreateDisk(), Throws.InstanceOf<IOException>());
        Assert.That(File.ReadAllText(DiskFile), Is.EqualTo("important"));
        using (CreateDisk(Options() with { Overwrite = true })) { }
        Assert.That(VirtualDisk.TryReadHeader(DiskFile, out _));
    }

    [Test]
    public void Failing_to_create_leaves_nothing_behind() {
        Assert.That(() => CreateDisk(Options() with { MaximumLength = 1 }), Throws.InstanceOf<ArgumentException>());
        Assert.That(() => CreateDisk(Options() with { ClusterSize = (ClusterSize)3 }), Throws.InstanceOf<ArgumentException>());
        Assert.That(() => CreateDisk(Options() with { Password = "unused" }), Throws.InstanceOf<ArgumentException>());
        Assert.That(() => CreateDisk(Options() with { KeyDerivationIterations = 1 }), Throws.InstanceOf<ArgumentException>());
        Assert.That(() => CreateDisk(Options() with { Encryption = EncryptionType.Aes256Gcm }),
            Throws.TypeOf<InvalidPasswordException>().With.Property("PasswordMissing").True);
        Assert.That(Directory.GetFileSystemEntries(Folder), Is.Empty);
    }

    [Test]
    public void The_options_do_not_reveal_the_password() {
        Assert.That(Options(EncryptionType.Aes256Gcm).ToString(), Does.Not.Contain(Password));
    }

    [Test]
    public void Only_one_writer_can_open_a_disk() {
        using VirtualDisk disk = CreateDisk();
        Assert.That(() => OpenDisk(), Throws.InstanceOf<IOException>());
        Assert.That(() => OpenDisk(true), Throws.InstanceOf<IOException>());
    }

    [Test]
    public void Several_readers_can_open_a_disk() {
        using (VirtualDisk disk = CreateDisk()) {
            disk.Files.WriteAllText("/a", "text");
        }

        using VirtualDisk first = OpenDisk(true);
        using VirtualDisk second = OpenDisk(true);
        Assert.That(first.Files.ReadAllText("/a"), Is.EqualTo(second.Files.ReadAllText("/a")));
        Assert.That(first.IsReadOnly);
        Assert.That(() => first.Files.CreateDirectory("/b"), Throws.TypeOf<InvalidDiskOperationException>());
        Assert.That(() => first.BeginTransaction(), Throws.TypeOf<InvalidDiskOperationException>());
    }

    [Test]
    public void The_header_is_available_without_the_password() {
        using (CreateDisk(Options(EncryptionType.ChaCha20Poly1305, CompressionType.Brotli))) { }
        VirtualDiskHeader header = VirtualDisk.ReadHeader(DiskFile);
        Assert.That(header.IsEncrypted);
        Assert.That(header.Encryption, Is.EqualTo(EncryptionType.ChaCha20Poly1305));
        Assert.That(header.Compression, Is.EqualTo(CompressionType.Brotli));
    }

    [Test]
    public void Other_files_are_not_disks() {
        string text = CreateHostFile("file.txt", Encoding.UTF8.GetBytes(new string('x', 5000)));
        string empty = CreateHostFile("empty.txt", []);
        Assert.That(VirtualDisk.TryReadHeader(text, out _), Is.False);
        Assert.That(VirtualDisk.TryReadHeader(empty, out _), Is.False);
        Assert.That(VirtualDisk.TryReadHeader(Path.Combine(Folder, "missing"), out _), Is.False);
        Assert.That(VirtualDisk.TryReadHeader(null, out _), Is.False);
        Assert.That(() => VirtualDisk.Open(text), Throws.TypeOf<InvalidDiskFormatException>());
        Assert.That(() => VirtualDisk.Open(Path.Combine(Folder, "missing")), Throws.TypeOf<FileNotFoundException>());
    }

    [Test]
    public void Disks_with_an_unknown_version_are_rejected() {
        using (CreateDisk()) { }
        byte[] content = File.ReadAllBytes(DiskFile);
        content[3] = 99;
        File.WriteAllBytes(DiskFile, content);
        Assert.That(() => VirtualDisk.Open(DiskFile),
            Throws.TypeOf<UnsupportedDiskVersionException>().With.Message.Contains("Version 99"));
    }

    [Test]
    public void Settings_can_be_changed() {
        using (VirtualDisk disk = CreateDisk()) {
            disk.SetLabel("New label");
            disk.SetMaximumLength(10_000_000);
            disk.ApplicationData = new byte[] { 1, 2, 3 };
            Assert.That(() => disk.SetMaximumLength(1), Throws.InstanceOf<ArgumentException>());
            Assert.That(() => disk.ApplicationData = new byte[5000], Throws.InstanceOf<ArgumentException>());
        }

        using VirtualDisk reopened = OpenDisk();
        Assert.That(reopened.Info.Label, Is.EqualTo("New label"));
        Assert.That(reopened.Info.MaximumLength, Is.EqualTo(10_000_000));
        Assert.That(reopened.ApplicationData.ToArray(), Is.EqualTo(new byte[] { 1, 2, 3 }));
    }

    [Test]
    public void A_full_disk_rejects_files_but_can_still_be_cleaned() {
        using VirtualDisk disk = CreateDisk(Options() with { MaximumLength = 200_000 });
        disk.Files.WriteAllBytes("/first", RandomBytes(150_000));
        long used = disk.Info.UsedSpace;
        Assert.That(() => disk.Files.WriteAllBytes("/second", RandomBytes(100_000)),
            Throws.TypeOf<DiskFullException>().With.Property("MaximumLength").EqualTo(200_000));
        Assert.That(disk.Files.Exists("/second"), Is.False);
        Assert.That(disk.Info.UsedSpace, Is.EqualTo(used));
        disk.Files.Delete("/first");
        disk.Files.WriteAllBytes("/second", RandomBytes(100_000));
        AssertHealthy(disk);
    }

    [Test]
    public void Deleting_gives_space_back_to_the_host() {
        using VirtualDisk disk = CreateDisk();
        long empty = disk.Info.Length;
        disk.Files.WriteAllBytes("/large", RandomBytes(3_000_000));
        Assert.That(disk.Info.Length, Is.GreaterThan(3_000_000));
        disk.Files.Delete("/large");
        disk.Files.CreateDirectory("/x");
        Assert.That(new FileInfo(DiskFile).Length, Is.LessThanOrEqualTo(empty + 2 * 4096));
    }

    [Test]
    public void Changes_are_reported_after_they_are_saved() {
        using VirtualDisk disk = CreateDisk();
        List<string> changes = [];
        disk.Changed += (_, e) => changes.Add($"{e.Change} {e.Path} {e.NewPath}".Trim());
        disk.Files.WriteAllText("/a/b", "1");
        disk.Files.WriteAllText("/a/b", "2", true);
        disk.Files.Rename("/a/b", "c");
        disk.Files.Copy("/a/c", "/d");
        disk.Files.Move("/d", "/a/d");
        disk.Files.SetAttributes("/a/d", EntryAttributes.Hidden);
        Guid id = disk.RecycleBin.Recycle("/a/d").Id;
        disk.RecycleBin.Restore(id, "/e");
        disk.Files.Delete("/e");
        disk.Maintenance.Format();
        Assert.That(() => disk.Files.Delete("/missing"), Throws.TypeOf<EntryNotFoundException>());
        Assert.That(changes, Is.EqualTo(new[] {
            "Created /a", "Created /a/b", "Modified /a/b", "Renamed /a/b /a/c", "Copied /a/c /d", "Moved /d /a/d", "Modified /a/d",
            "Recycled /a/d", "Restored /a/d /e", "Deleted /e", "Formatted /"
        }));
    }

    [Test]
    public void A_closed_disk_cannot_be_used() {
        VirtualDisk disk = CreateDisk();
        disk.Dispose();
        disk.Dispose();
        Assert.That(() => disk.Files.Exists("/"), Throws.TypeOf<ObjectDisposedException>());
        Assert.That(() => disk.Files.CreateDirectory("/a"), Throws.TypeOf<ObjectDisposedException>());
    }

    [Test]
    public void Several_threads_can_use_the_same_disk() {
        using VirtualDisk disk = CreateDisk(Options(compression: CompressionType.Zstandard));
        Parallel.For(0, 40, i => {
            byte[] content = RandomBytes(20_000 + i, i);
            disk.Files.WriteAllBytes($"/{i}", content);
            Assert.That(disk.Files.ReadAllBytes($"/{i}"), Is.EqualTo(content));
        });

        Assert.That(disk.Files.List("/"), Has.Count.EqualTo(40));
        AssertHealthy(disk);
    }
}
