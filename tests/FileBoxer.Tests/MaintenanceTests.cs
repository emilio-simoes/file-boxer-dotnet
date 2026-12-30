using FileBoxer.FileSystem;
using FileBoxer.Maintenance;

namespace FileBoxer.Tests;

public class MaintenanceTests : DiskTest {
    private string BackupFile => Path.Combine(Folder, "test.fbak");

    [TestCase(EncryptionType.None)]
    [TestCase(EncryptionType.Aes256Gcm)]
    public void Defragmenting_puts_files_in_one_piece(EncryptionType encryption) {
        using VirtualDisk disk = CreateDisk(Options(encryption) with { MaximumLength = 1_000_000 });
        for (int i = 0; i < 18; i++) {
            disk.Files.WriteAllBytes($"/{i}", RandomBytes(50_000, i));
        }

        for (int i = 0; i < 18; i += 2) {
            disk.Files.Delete($"/{i}");
        }

        byte[] large = RandomBytes(300_000, 99);
        disk.Files.WriteAllBytes("/large", large);
        disk.RecycleBin.Recycle("/1");
        Assert.That(disk.Info.Fragmentation, Is.GreaterThan(0));

        disk.Maintenance.Defragment();
        VirtualDiskInfo info = disk.Info;
        Assert.That(info.Fragmentation, Is.Zero);
        Assert.That(info.Length, Is.EqualTo(info.UsedSpace));
        Assert.That(disk.Files.ReadAllBytes("/large"), Is.EqualTo(large));
        disk.Files.WriteAllText("/after", "works");
        disk.Dispose();

        using VirtualDisk reopened = OpenDisk();
        Assert.That(reopened.Files.ReadAllBytes("/17"), Is.EqualTo(RandomBytes(50_000, 17)));
        Assert.That(reopened.Files.ReadAllText("/after"), Is.EqualTo("works"));
        Assert.That(reopened.RecycleBin.List(), Has.Count.EqualTo(1));
        AssertHealthy(reopened);
        Assert.That(Directory.GetFiles(Folder), Has.Length.EqualTo(1));
    }

    [Test]
    public void Cancelling_a_defragmentation_changes_nothing() {
        using VirtualDisk disk = CreateDisk();
        disk.Files.WriteAllBytes("/a", RandomBytes(50_000));
        Assert.That(() => disk.Maintenance.Defragment(null, new CancellationToken(true)), Throws.InstanceOf<OperationCanceledException>());
        disk.Files.WriteAllText("/b", "still works");
        AssertHealthy(disk);
        Assert.That(Directory.GetFiles(Folder), Has.Length.EqualTo(1));
    }

    [Test]
    public void Formatting_deletes_everything_but_the_settings() {
        using VirtualDisk disk = CreateDisk(Options(EncryptionType.Aes256Gcm) with { Label = "Kept" });
        disk.Files.WriteAllBytes("/a", RandomBytes(500_000));
        disk.Files.WriteAllText("/b", "");
        disk.RecycleBin.Recycle("/b");
        disk.Maintenance.Format();
        Assert.That(disk.Files.List("/", true), Is.Empty);
        Assert.That(disk.RecycleBin.List(), Is.Empty);
        disk.Dispose();
        Assert.That(new FileInfo(DiskFile).Length, Is.LessThan(530_000));
        using VirtualDisk reopened = OpenDisk();
        Assert.That(reopened.Info.Label, Is.EqualTo("Kept"));
        Assert.That(reopened.Info.UsedSpace, Is.LessThan(20_000));
    }

    [Test]
    public void Verification_includes_the_recycle_bin() {
        using VirtualDisk disk = CreateDisk();
        disk.Files.WriteAllText("/a", "1");
        disk.Files.WriteAllText("/b/c", "2");
        disk.RecycleBin.Recycle("/b");
        Assert.That(disk.Maintenance.Verify(), Has.Property("CheckedFiles").EqualTo(2).And.Property("IsHealthy").True);
    }

    [Test]
    public void Backups_can_be_restored() {
        using (VirtualDisk disk = CreateDisk(Options(EncryptionType.Aes256Gcm))) {
            disk.Files.WriteAllBytes("/a", RandomBytes(300_000));
            disk.Maintenance.Backup(BackupFile);
            Assert.That(() => disk.Maintenance.Backup(BackupFile), Throws.InstanceOf<IOException>());
            Assert.That(() => disk.Maintenance.Backup(DiskFile, true), Throws.TypeOf<InvalidDiskOperationException>());
            disk.Files.Delete("/a");
        }

        Assert.That(() => DiskBackup.Restore(BackupFile, DiskFile), Throws.TypeOf<HostFileExistsException>());
        DiskBackup.Restore(BackupFile, DiskFile, true);
        using VirtualDisk restored = OpenDisk();
        Assert.That(restored.Files.ReadAllBytes("/a"), Is.EqualTo(RandomBytes(300_000)));
        AssertHealthy(restored);
    }

    [Test]
    public void Closed_disks_can_be_backed_up_without_the_password() {
        using (CreateDisk(Options(EncryptionType.Aes256Gcm))) {
            Assert.That(() => DiskBackup.Create(DiskFile, BackupFile), Throws.InstanceOf<IOException>());
        }

        DiskBackup.Create(DiskFile, BackupFile);
        string restored = Path.Combine(Folder, "restored.fbox");
        DiskBackup.Restore(BackupFile, restored);
        Assert.That(File.ReadAllBytes(restored), Is.EqualTo(File.ReadAllBytes(DiskFile)));
        Assert.That(() => DiskBackup.Create(BackupFile, restored, true), Throws.TypeOf<InvalidDiskFormatException>());
    }

    [Test]
    public void Damaged_backups_never_replace_a_disk() {
        using (VirtualDisk disk = CreateDisk()) {
            disk.Files.WriteAllBytes("/a", RandomBytes(300_000));
            disk.Maintenance.Backup(BackupFile);
        }

        byte[] disk1 = File.ReadAllBytes(DiskFile);
        byte[] backup = File.ReadAllBytes(BackupFile);
        for (int i = 0; i < 30; i++) {
            byte[] damaged = (byte[])backup.Clone();
            damaged[i * (backup.Length / 30)] ^= 0x55;
            File.WriteAllBytes(BackupFile, damaged);
            Assert.That(() => DiskBackup.Restore(BackupFile, DiskFile, true), Throws.InstanceOf<IOException>(), $"Position {i}");
        }

        File.WriteAllBytes(BackupFile, backup[..^100]);
        Assert.That(() => DiskBackup.Restore(BackupFile, DiskFile, true), Throws.TypeOf<DiskCorruptedException>());
        File.WriteAllText(BackupFile, "not a backup at all");
        Assert.That(() => DiskBackup.Restore(BackupFile, DiskFile, true), Throws.TypeOf<InvalidDiskFormatException>());
        Assert.That(File.ReadAllBytes(DiskFile), Is.EqualTo(disk1));
        Assert.That(Directory.GetFiles(Folder), Has.Length.EqualTo(2));
    }
}
