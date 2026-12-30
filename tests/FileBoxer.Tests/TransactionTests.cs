using FileBoxer.FileSystem;

namespace FileBoxer.Tests;

public class TransactionTests : DiskTest {
    [Test]
    public void Committed_changes_are_saved_together() {
        using (VirtualDisk disk = CreateDisk()) {
            int changes = 0;
            disk.Changed += (_, _) => changes++;
            using DiskTransaction transaction = disk.BeginTransaction();
            for (int i = 0; i < 100; i++) {
                disk.Files.WriteAllText($"/{i}", "text");
            }

            Assert.That(changes, Is.Zero);
            transaction.Commit();
            Assert.That(changes, Is.EqualTo(100));
            Assert.That(() => transaction.Commit(), Throws.TypeOf<ObjectDisposedException>());
        }

        using VirtualDisk reopened = OpenDisk();
        Assert.That(reopened.Files.List("/"), Has.Count.EqualTo(100));
    }

    [Test]
    public void Changes_without_a_commit_are_undone() {
        using VirtualDisk disk = CreateDisk();
        disk.Files.WriteAllText("/a", "original");
        long used = disk.Info.UsedSpace;
        using (disk.BeginTransaction()) {
            disk.Files.WriteAllText("/a", "changed", true);
            disk.Files.WriteAllBytes("/b", RandomBytes(100_000));
            Assert.That(() => disk.BeginTransaction(), Throws.TypeOf<InvalidDiskOperationException>());
            Assert.That(() => disk.Maintenance.Defragment(), Throws.TypeOf<InvalidDiskOperationException>());
        }

        Assert.That(disk.Files.ReadAllText("/a"), Is.EqualTo("original"));
        Assert.That(disk.Files.Exists("/b"), Is.False);
        Assert.That(disk.Info.UsedSpace, Is.EqualTo(used));
        disk.Files.WriteAllText("/c", "after");
        AssertHealthy(disk);
    }

    [Test]
    public void An_interrupted_save_keeps_the_previous_state() {
        using (VirtualDisk disk = CreateDisk()) {
            disk.Files.WriteAllBytes("/first", RandomBytes(50_000));
        }

        byte[] before = File.ReadAllBytes(DiskFile);
        using (VirtualDisk disk = OpenDisk()) {
            disk.Files.WriteAllBytes("/second", RandomBytes(50_000, 2));
            disk.Files.Delete("/first");
        }

        // Everything except the superblocks was written when the power failed.
        byte[] after = File.ReadAllBytes(DiskFile);
        using (VirtualDisk disk = OpenDisk()) {
            Assert.That(disk.Files.Exists("/second"));
        }

        byte[] interrupted = new byte[Math.Max(before.Length, after.Length)];
        before.CopyTo(interrupted, 0);
        File.WriteAllBytes(DiskFile, interrupted);
        using VirtualDisk recovered = OpenDisk();
        Assert.That(recovered.Files.ReadAllBytes("/first"), Is.EqualTo(RandomBytes(50_000)));
        recovered.Files.CreateDirectory("/x");
        Assert.That(recovered.Info.Length, Is.EqualTo(recovered.Info.UsedSpace).Within(3 * 4096), "Space left over is recovered");
    }

    [Test]
    public void A_torn_superblock_falls_back_to_the_previous_one() {
        using (VirtualDisk disk = CreateDisk()) {
            disk.Files.WriteAllText("/a", "1");
            disk.Files.WriteAllText("/b", "2");
        }

        byte[] content = File.ReadAllBytes(DiskFile);
        long first = ReadSequence(content, 1024);
        long second = ReadSequence(content, 2048);
        content[(first > second ? 1024 : 2048) + 100] ^= 0xFF;
        File.WriteAllBytes(DiskFile, content);
        using VirtualDisk recovered = OpenDisk();
        Assert.That(recovered.Files.ReadAllText("/a"), Is.EqualTo("1"));
        Assert.That(recovered.Files.Exists("/b"), Is.False);
    }

    /// <summary>Makes the same random changes to a disk and to a dictionary, which must always agree.</summary>
    [Test]
    public void Random_operations_match_a_simple_model([Values(1, 2, 3, 4)] int seed) {
        Random random = new(seed);
        Dictionary<string, byte[]> model = [];
        Dictionary<Guid, (string Path, byte[] Content)> recycled = [];
        VirtualDisk disk = CreateDisk(Options((EncryptionType)(seed % 3), (CompressionType)(seed % 2 * 2)) with {
            ClusterSize = seed % 2 == 0 ? ClusterSize.ExtraSmall : ClusterSize.Default
        });

        try {
            for (int step = 0; step < 400; step++) {
                string path = $"/d{random.Next(4)}/f{random.Next(8)}";
                string other = $"/d{random.Next(4)}/f{random.Next(8)}";
                switch (random.Next(10)) {
                    case < 4:
                        model[path] = random.Next(2) == 0 ? RandomBytes(random.Next(300_000), step) : new byte[random.Next(300_000)];
                        disk.Files.WriteAllBytes(path, model[path], true);
                        break;
                    case 4 when model.ContainsKey(path):
                        disk.Files.Delete(path);
                        model.Remove(path);
                        break;
                    case 5 when model.ContainsKey(path) && path != other && disk.Files.Exists(DiskPath.Parse(other).Parent):
                        disk.Files.Copy(path, other, true);
                        model[other] = model[path];
                        break;
                    case 6 when model.ContainsKey(path) && path != other && disk.Files.Exists(DiskPath.Parse(other).Parent):
                        disk.Files.Move(path, other, true);
                        model.Remove(path, out byte[]? moved);
                        model[other] = moved!;
                        break;
                    case 7 when model.ContainsKey(path):
                        recycled.Add(disk.RecycleBin.Recycle(path).Id, (path, model[path]));
                        model.Remove(path);
                        break;
                    case 8 when recycled.FirstOrDefault(item => !model.ContainsKey(item.Value.Path)) is { Value.Content: not null } item:
                        disk.RecycleBin.Restore(item.Key);
                        model[item.Value.Path] = item.Value.Content;
                        recycled.Remove(item.Key);
                        break;
                    case 9 when step % 5 == 0:
                        disk.Maintenance.Defragment();
                        Assert.That(disk.Info.Fragmentation, Is.Zero);
                        break;
                    case 9:
                        disk.Dispose();
                        disk = OpenDisk();
                        break;
                }
            }

            AssertHealthy(disk);
            Assert.That(Paths(disk.Finder.Find(new Search.SearchQuery { Kind = EntryKind.File })), Is.EquivalentTo(model.Keys));
            foreach ((string path, byte[] content) in model) {
                Assert.That(disk.Files.ReadAllBytes(path).AsSpan().SequenceEqual(content), path);
            }
        } finally {
            disk.Dispose();
        }
    }

    private static long ReadSequence(byte[] content, int offset) {
        return System.Buffers.Binary.BinaryPrimitives.ReadInt64BigEndian(content.AsSpan(offset));
    }
}
