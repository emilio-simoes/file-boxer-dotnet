using System.Buffers.Binary;
using FileBoxer.Security;

namespace FileBoxer.Storage;

/// <summary>
/// Points to the current metadata. There are two copies, written alternately, so an interrupted write never damages the previous state.
/// </summary>
internal sealed record Superblock(long Sequence, long MetadataStart, long MetadataClusters, long MetadataLength, long MetadataStoredLength,
    byte[] MetadataSalt, KeySlot? Key) {
    private const int Size = 256;
    private const int FirstOffset = 1024;
    private const int SecondOffset = 2048;
    private const int ChecksumOffset = Size - sizeof(uint);

    public void Write(DiskFile file) {
        byte[] buffer = new byte[Size];
        BinaryPrimitives.WriteInt64BigEndian(buffer, Sequence);
        BinaryPrimitives.WriteInt64BigEndian(buffer.AsSpan(8), MetadataStart);
        BinaryPrimitives.WriteInt64BigEndian(buffer.AsSpan(16), MetadataClusters);
        BinaryPrimitives.WriteInt64BigEndian(buffer.AsSpan(24), MetadataLength);
        BinaryPrimitives.WriteInt64BigEndian(buffer.AsSpan(32), MetadataStoredLength);
        MetadataSalt.CopyTo(buffer.AsSpan(40));
        if (Key is not null) {
            BinaryPrimitives.WriteInt32BigEndian(buffer.AsSpan(72), Key.Iterations);
            Key.Salt.CopyTo(buffer.AsSpan(76));
            Key.Nonce.CopyTo(buffer.AsSpan(108));
            Key.WrappedKey.CopyTo(buffer.AsSpan(120));
            Key.Tag.CopyTo(buffer.AsSpan(152));
        }

        BinaryPrimitives.WriteUInt32BigEndian(buffer.AsSpan(ChecksumOffset),
            ChecksumProtectorFactory.Compute(buffer.AsSpan(0, ChecksumOffset)));

        file.Write(Sequence % 2 == 0 ? FirstOffset : SecondOffset, buffer);
    }

    public static Superblock ReadCurrent(DiskFile file) {
        Superblock? first = TryRead(file, FirstOffset);
        Superblock? second = TryRead(file, SecondOffset);
        Superblock? current = (first?.Sequence ?? 0) > (second?.Sequence ?? 0) ? first : second;
        return current ?? throw new DiskCorruptedException("The virtual disk has no valid file system.");
    }

    private static Superblock? TryRead(DiskFile file, long offset) {
        if (file.Length < offset + Size) {
            return null;
        }

        byte[] buffer = new byte[Size];
        file.Read(offset, buffer);
        if (BinaryPrimitives.ReadUInt32BigEndian(buffer.AsSpan(ChecksumOffset)) !=
            ChecksumProtectorFactory.Compute(buffer.AsSpan(0, ChecksumOffset))) {
            return null;
        }

        int iterations = BinaryPrimitives.ReadInt32BigEndian(buffer.AsSpan(72));
        KeySlot? key = iterations == 0 ? null : new KeySlot(iterations, buffer[76..108], buffer[108..120], buffer[120..152], buffer[152..168]);

        return new Superblock(
            BinaryPrimitives.ReadInt64BigEndian(buffer),
            BinaryPrimitives.ReadInt64BigEndian(buffer.AsSpan(8)),
            BinaryPrimitives.ReadInt64BigEndian(buffer.AsSpan(16)),
            BinaryPrimitives.ReadInt64BigEndian(buffer.AsSpan(24)),
            BinaryPrimitives.ReadInt64BigEndian(buffer.AsSpan(32)),
            buffer[40..72],
            key);
    }
}
