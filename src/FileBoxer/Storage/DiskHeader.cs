using System.Buffers.Binary;
using System.Text;
using FileBoxer.Security;

namespace FileBoxer.Storage;

/// <summary>The part of the disk file that identifies it. It is written once and never changes.</summary>
internal sealed record DiskHeader(Guid Id, DateTimeOffset CreatedOn, ClusterSize ClusterSize, CompressionType Compression,
    EncryptionType Encryption) {
    public const int Size = 64;
    public const ushort CurrentVersion = 1;

    /// <summary>The space reserved for the header and the superblocks. Clusters start after it.</summary>
    public const int ReservedLength = 4096;

    private const ushort MagicNumber = 0x42CD;
    private const int DescriptionOffset = 4;
    private const int CreatedOnOffset = 20;
    private const int IdOffset = 28;
    private const int ClusterSizeOffset = 44;
    private const int EncryptionOffset = 48;
    private const int CompressionOffset = 49;
    private const int ChecksumOffset = 60;

    private static ReadOnlySpan<byte> Description => "File Boxer File"u8;

    public byte[] ToBytes() {
        byte[] buffer = new byte[Size];
        BinaryPrimitives.WriteUInt16BigEndian(buffer, MagicNumber);
        BinaryPrimitives.WriteUInt16BigEndian(buffer.AsSpan(2), CurrentVersion);
        Description.CopyTo(buffer.AsSpan(DescriptionOffset));
        BinaryPrimitives.WriteInt64BigEndian(buffer.AsSpan(CreatedOnOffset), CreatedOn.ToUnixTimeMilliseconds());
        Id.TryWriteBytes(buffer.AsSpan(IdOffset), true, out _);
        BinaryPrimitives.WriteInt32BigEndian(buffer.AsSpan(ClusterSizeOffset), (int)ClusterSize);
        buffer[EncryptionOffset] = (byte)Encryption;
        buffer[CompressionOffset] = (byte)Compression;
        BinaryPrimitives.WriteUInt32BigEndian(buffer.AsSpan(ChecksumOffset),
            ChecksumProtectorFactory.Compute(buffer.AsSpan(0, ChecksumOffset)));

        return buffer;
    }

    public static DiskHeader Read(DiskFile file) {
        if (file.Length < Size) {
            throw new InvalidDiskFormatException($"'{file.Path}' is not a virtual disk.");
        }

        byte[] buffer = new byte[Size];
        file.Read(0, buffer);
        if (BinaryPrimitives.ReadUInt16BigEndian(buffer) != MagicNumber ||
            !buffer.AsSpan(DescriptionOffset, Description.Length).SequenceEqual(Description)) {
            throw new InvalidDiskFormatException($"'{file.Path}' is not a virtual disk.");
        }

        ushort version = BinaryPrimitives.ReadUInt16BigEndian(buffer.AsSpan(2));
        if (version != CurrentVersion) {
            throw new UnsupportedDiskVersionException($"Version {version} of the virtual disk format is not supported.");
        }

        if (BinaryPrimitives.ReadUInt32BigEndian(buffer.AsSpan(ChecksumOffset)) !=
            ChecksumProtectorFactory.Compute(buffer.AsSpan(0, ChecksumOffset))) {
            throw new DiskCorruptedException("The header of the virtual disk is damaged.");
        }

        DiskHeader header = new(
            new Guid(buffer.AsSpan(IdOffset, 16), true),
            DateTimeOffset.FromUnixTimeMilliseconds(BinaryPrimitives.ReadInt64BigEndian(buffer.AsSpan(CreatedOnOffset))),
            (ClusterSize)BinaryPrimitives.ReadInt32BigEndian(buffer.AsSpan(ClusterSizeOffset)),
            (CompressionType)buffer[CompressionOffset],
            (EncryptionType)buffer[EncryptionOffset]);

        if (!Enum.IsDefined(header.ClusterSize) || !Enum.IsDefined(header.Compression) || !Enum.IsDefined(header.Encryption)) {
            throw new UnsupportedDiskVersionException("The virtual disk uses options that this version does not support.");
        }

        return header;
    }
}
