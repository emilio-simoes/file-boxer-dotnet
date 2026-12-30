using FileBoxer.FileSystem;
using FileBoxer.Storage;

namespace FileBoxer.Tests;

/// <summary>Checks that contents survive every combination of options.</summary>
public class StorageTests : DiskTest {
    private const int Block = BlockFormat.BlockSize;

    [Test]
    public void Contents_survive([Values] EncryptionType encryption, [Values] CompressionType compression,
        [Values(ClusterSize.ExtraSmall, ClusterSize.Fat32)] ClusterSize clusterSize) {
        int[] lengths = [0, 1, 511, 512, 513, Block - 1, Block, Block + 1, 3 * Block, 1_500_000];
        using (VirtualDisk disk = CreateDisk(Options(encryption, compression) with { ClusterSize = clusterSize })) {
            foreach (int length in lengths) {
                disk.Files.WriteAllBytes($"/random/{length}", RandomBytes(length, length));
                disk.Files.WriteAllBytes($"/zeros/{length}", new byte[length]);
            }
        }

        using VirtualDisk reopened = OpenDisk();
        foreach (int length in lengths) {
            Assert.That(reopened.Files.ReadAllBytes($"/random/{length}"), Is.EqualTo(RandomBytes(length, length)));
            Assert.That(reopened.Files.ReadAllBytes($"/zeros/{length}"), Is.EqualTo(new byte[length]));
            Assert.That(reopened.Files.GetFile($"/random/{length}").Length, Is.EqualTo(length));
        }

        AssertHealthy(reopened);
    }

    [TestCase(CompressionType.Brotli)]
    [TestCase(CompressionType.Zstandard)]
    public void Compression_saves_space_only_when_it_helps(CompressionType compression) {
        using VirtualDisk disk = CreateDisk(Options(EncryptionType.Aes256Gcm, compression));
        FileEntry zeros = disk.Files.WriteAllBytes("/zeros", new byte[1_000_000]);
        FileEntry random = disk.Files.WriteAllBytes("/random", RandomBytes(1_000_000));
        Assert.That(zeros.IsCompressed);
        Assert.That(zeros.SizeOnDisk, Is.LessThan(10_000));
        Assert.That(random.IsCompressed, Is.False);
        Assert.That(random.SizeOnDisk, Is.LessThan(1_010_000));
    }

    [Test]
    public void Streams_can_seek() {
        byte[] content = RandomBytes(5 * Block + 100);
        new byte[Block].CopyTo(content, Block);
        using VirtualDisk disk = CreateDisk(Options(EncryptionType.Aes256Gcm, CompressionType.Zstandard));
        disk.Files.WriteAllBytes("/a", content);
        using Stream stream = disk.Files.OpenRead("/a");
        Assert.That(stream.Length, Is.EqualTo(content.Length));
        Random random = new(3);
        for (int i = 0; i < 100; i++) {
            int start = random.Next(content.Length);
            byte[] buffer = new byte[Math.Min(random.Next(1, 200_000), content.Length - start)];
            stream.Seek(start, SeekOrigin.Begin);
            stream.ReadExactly(buffer);
            Assert.That(buffer.AsSpan().SequenceEqual(content.AsSpan(start, buffer.Length)));
        }

        Assert.That(stream.Seek(-10, SeekOrigin.End), Is.EqualTo(content.Length - 10));
        Assert.That(stream.Read(new byte[100], 0, 100), Is.EqualTo(10));
        Assert.That(stream.ReadByte(), Is.EqualTo(-1));
        Assert.That(() => stream.Seek(-1, SeekOrigin.Begin), Throws.InstanceOf<IOException>());
        Assert.That(stream.CanWrite, Is.False);
    }

    [Test]
    public void An_open_stream_keeps_its_contents() {
        byte[] content = RandomBytes(400_000);
        using VirtualDisk disk = CreateDisk();
        disk.Files.WriteAllBytes("/a", content);
        using (Stream stream = disk.Files.OpenRead("/a")) {
            disk.Files.Delete("/a");
            disk.Files.WriteAllBytes("/b", RandomBytes(400_000, 2));
            byte[] read = new byte[content.Length];
            stream.ReadExactly(read);
            Assert.That(read, Is.EqualTo(content));
            Assert.That(() => disk.Maintenance.Defragment(), Throws.TypeOf<InvalidDiskOperationException>());
        }

        disk.Files.CreateDirectory("/c");
        Assert.That(disk.Info.UsedSpace, Is.LessThan(450_000));
        AssertHealthy(disk);
    }

    [Test]
    public void Slow_streams_are_read_completely() {
        byte[] content = RandomBytes(Block + 5000);
        using VirtualDisk disk = CreateDisk();
        disk.Files.WriteFile("/a", new TrickleStream(content));
        Assert.That(disk.Files.ReadAllBytes("/a"), Is.EqualTo(content));
    }

    private sealed class TrickleStream(byte[] content) : MemoryStream(content) {
        public override int Read(Span<byte> buffer) {
            return base.Read(buffer[..Math.Min(buffer.Length, 777)]);
        }
    }
}
