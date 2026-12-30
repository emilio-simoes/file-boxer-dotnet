using System.Text;
using FileBoxer.FileSystem;
using FileBoxer.Storage;

namespace FileBoxer.Tests;

[TestFixture(EncryptionType.Aes256Gcm)]
[TestFixture(EncryptionType.ChaCha20Poly1305)]
public class SecurityTests(EncryptionType encryption) : DiskTest {
    [Test]
    public void The_right_password_is_needed() {
        using (CreateDisk(Options(encryption))) { }
        Assert.That(() => OpenDisk(password: "wrong"), Throws.TypeOf<InvalidPasswordException>().With.Property("PasswordMissing").False);
        Assert.That(() => OpenDisk(password: null), Throws.TypeOf<InvalidPasswordException>().With.Property("PasswordMissing").True);
        using VirtualDisk disk = OpenDisk();
        Assert.That(disk.Files.List("/"), Is.Empty);
    }

    [Test]
    public void The_same_password_typed_on_another_platform_works() {
        using (CreateDisk(Options(encryption) with { Password = "caf\u00e9" })) { }
        using VirtualDisk disk = OpenDisk(password: "cafe\u0301");
        Assert.That(disk.Info.IsEncrypted);
    }

    [Test]
    public void Nothing_readable_is_stored() {
        using (VirtualDisk disk = CreateDisk(Options(encryption) with { Label = "SecretLabel", Owner = "SecretOwner" })) {
            disk.Files.WriteAllText("/SecretName/file", string.Concat(Enumerable.Repeat("SecretContent ", 1000)));
            Assert.That(disk.Files.GetFile("/SecretName/file").IsEncrypted);
        }

        Assert.That(Encoding.Latin1.GetString(File.ReadAllBytes(DiskFile)), Does.Not.Contain("Secret"));
    }

    [Test]
    public void Equal_files_are_stored_differently() {
        byte[] content = new byte[4096 * 4];
        using (VirtualDisk disk = CreateDisk(Options(encryption))) {
            disk.Files.WriteAllBytes("/a", content);
            disk.Files.WriteAllBytes("/b", content);
        }

        HashSet<string> clusters = [];
        byte[] stored = File.ReadAllBytes(DiskFile);
        for (int offset = 4096; offset < stored.Length; offset += 4096) {
            Assert.That(clusters.Add(Convert.ToHexString(stored, offset, 4096)));
        }
    }

    [Test]
    public void Any_changed_byte_in_a_file_is_detected() {
        using (VirtualDisk disk = CreateDisk(Options(encryption))) {
            disk.Files.WriteAllBytes("/a", RandomBytes(5000));
        }

        byte[] original = File.ReadAllBytes(DiskFile);
        // Every changed byte in use must be noticed, either when opening the disk or when reading the file.
        int detected = 0;
        for (int offset = 4096; offset < original.Length; offset += 397) {
            byte[] changed = (byte[])original.Clone();
            changed[offset] ^= 1;
            File.WriteAllBytes(DiskFile, changed);
            try {
                using VirtualDisk disk = OpenDisk();
                Assert.That(disk.Files.ReadAllBytes("/a"), Is.EqualTo(RandomBytes(5000)));
            } catch (DiskCorruptedException) {
                detected++;
            }
        }

        Assert.That(detected, Is.GreaterThanOrEqualTo(12));
    }

    [Test]
    public void The_password_can_be_changed() {
        using (VirtualDisk disk = CreateDisk(Options(encryption))) {
            disk.Files.WriteAllText("/a", "text");
            Assert.That(() => disk.ChangePassword("wrong", "new"), Throws.TypeOf<InvalidPasswordException>());
            Assert.That(() => disk.ChangePassword(Password, ""), Throws.TypeOf<InvalidPasswordException>());
            disk.ChangePassword(Password, "new");
        }

        Assert.That(() => OpenDisk(), Throws.TypeOf<InvalidPasswordException>());
        using VirtualDisk reopened = OpenDisk(password: "new");
        Assert.That(reopened.Files.ReadAllText("/a"), Is.EqualTo("text"));
    }

    [TestCase(1024)]
    [TestCase(2048)]
    public void The_previous_password_does_not_work_with_any_superblock(int superblockToDamage) {
        using (VirtualDisk disk = CreateDisk(Options(encryption))) {
            disk.ChangePassword(Password, "new");
        }

        byte[] content = File.ReadAllBytes(DiskFile);
        content[superblockToDamage] ^= 1;
        File.WriteAllBytes(DiskFile, content);
        Assert.That(() => OpenDisk(), Throws.TypeOf<InvalidPasswordException>());
    }
}

public class UnencryptedDiskSecurityTests : DiskTest {
    [Test]
    public void The_password_of_an_unencrypted_disk_cannot_be_changed() {
        using VirtualDisk disk = CreateDisk();
        Assert.That(() => disk.ChangePassword("", "new"), Throws.TypeOf<InvalidDiskOperationException>());
    }

    [Test]
    public void Accidental_damage_is_detected() {
        using (VirtualDisk disk = CreateDisk()) {
            disk.Files.WriteAllBytes("/good", RandomBytes(5000));
            disk.Files.WriteAllBytes("/bad", Encoding.ASCII.GetBytes("FIND ME" + new string('x', 5000)));
        }

        byte[] content = File.ReadAllBytes(DiskFile);
        content[content.AsSpan().IndexOf("FIND ME"u8)] ^= 1;
        File.WriteAllBytes(DiskFile, content);

        using VirtualDisk reopened = OpenDisk();
        Assert.That(() => reopened.Files.ReadAllBytes("/bad"), Throws.TypeOf<DiskCorruptedException>());
        Assert.That(reopened.Files.ReadAllBytes("/good"), Is.EqualTo(RandomBytes(5000)));
        Assert.That(reopened.Maintenance.Verify().DamagedFiles, Is.EqualTo(new[] { DiskPath.Parse("/bad") }));
        Assert.That(reopened.Maintenance.Verify().IsHealthy, Is.False);
    }

    [Test]
    public void Damaged_headers_are_detected() {
        using (CreateDisk()) { }
        byte[] content = File.ReadAllBytes(DiskFile);
        content[45] ^= 1;
        File.WriteAllBytes(DiskFile, content);
        Assert.That(() => OpenDisk(), Throws.TypeOf<DiskCorruptedException>());
    }

    [Test]
    public void Random_damage_never_causes_unexpected_errors() {
        using (VirtualDisk disk = CreateDisk()) {
            disk.Files.WriteAllBytes("/a/b", RandomBytes(5000));
            disk.RecycleBin.Recycle("/a/b");
            disk.Files.WriteAllBytes("/c", RandomBytes(5000));
        }

        byte[] original = File.ReadAllBytes(DiskFile);
        Random random = new(7);
        int opened = 0, rejected = 0;
        for (int i = 0; i < 1000; i++) {
            byte[] changed = (byte[])original.Clone();
            changed[random.Next(changed.Length)] ^= (byte)random.Next(1, 256);
            if (i % 4 == 0) {
                changed = changed[..random.Next(64, changed.Length)];
            }

            File.WriteAllBytes(DiskFile, changed);
            try {
                using VirtualDisk disk = OpenDisk();
                disk.Maintenance.Verify();
                opened++;
            } catch (VirtualDiskException) {
                // Any of the documented errors is fine.
                rejected++;
            }
        }

        Assert.That(opened, Is.GreaterThan(100));
        Assert.That(rejected, Is.GreaterThan(100));
    }

    [Test]
    public void Invalid_metadata_with_valid_checksums_never_causes_unexpected_errors() {
        DirectoryNode root = new() { Name = "", Owner = "me" };
        DirectoryNode directory = new() { Name = "directory", Owner = "me" };
        root.TryAdd(directory);
        root.TryAdd(new FileNode {
            Name = "file", Owner = "me", Content = new Blob(new byte[Blob.SaltSize], 10, 20, false, [new Extent(3, 1)])
        });

        directory.TryAdd(new FileNode { Name = "empty", Owner = "me" });
        DiskState state = new() { Label = "label", Owner = "me", MaximumLength = 1_000_000, Root = root };
        state.RecycleBin.Add(new RecycledNode(Guid.NewGuid(), "/old", Clock.Now, new FileNode { Name = "old", Owner = "me" }));
        using MemoryStream stream = new();
        DiskStateSerializer.Write(state, stream);
        byte[] original = stream.ToArray();

        Random random = new(11);
        int accepted = 0;
        for (int i = 0; i < 50_000; i++) {
            byte[] changed = (byte[])original.Clone();
            for (int j = random.Next(1, 4); j > 0; j--) {
                changed[random.Next(changed.Length)] = (byte)random.Next(256);
            }

            try {
                DiskStateSerializer.Read(new MemoryStream(changed));
                accepted++;
            } catch (VirtualDiskException) {
                // Expected.
            }
        }

        Assert.That(accepted, Is.InRange(100, 49_900));
    }
}
