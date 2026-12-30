using System.Buffers.Binary;
using FileBoxer.Compression;
using FileBoxer.Security;

namespace FileBoxer.Storage;

/// <summary>
/// Converts between a block of original contents and its stored form: a 4-byte header, the payload and the verification tag.
/// Data is compressed before it is encrypted, because encrypted data cannot be compressed.
/// </summary>
internal sealed class BlockFormat(ICompressor? compressor, IBlockProtectorFactory protectors) {
    public const int BlockSize = 128 * 1024;
    public const int HeaderSize = sizeof(uint);
    public const int MaximumTagSize = 16;
    public const int MaximumStoredSize = HeaderSize + BlockSize + MaximumTagSize;

    private const uint CompressedFlag = 0x8000_0000;
    private const uint FinalFlag = 0x4000_0000;
    private const uint LengthMask = 0x3FFF_FFFF;

    public IBlockProtector CreateProtector(byte[] salt) {
        return protectors.Create(salt);
    }

    /// <summary>Encodes a block and returns its stored size. The scratch buffer must have the size of a block.</summary>
    public int Encode(IBlockProtector protector, long index, bool isFinal, ReadOnlySpan<byte> source, Span<byte> destination,
        Span<byte> scratch, out bool isCompressed) {
        // Data that does not get smaller is stored as it is.
        int compressedLength = 0;
        isCompressed = compressor is not null && source.Length > 1 &&
            compressor.TryCompress(source, scratch[..(source.Length - 1)], out compressedLength);

        ReadOnlySpan<byte> payload = isCompressed ? scratch[..compressedLength] : source;
        Span<byte> header = destination[..HeaderSize];
        BinaryPrimitives.WriteUInt32BigEndian(header,
            (uint)payload.Length | (isCompressed ? CompressedFlag : 0) | (isFinal ? FinalFlag : 0));

        protector.Protect(index, header, payload, destination.Slice(HeaderSize, payload.Length),
            destination.Slice(HeaderSize + payload.Length, protector.TagSize));

        return HeaderSize + payload.Length + protector.TagSize;
    }

    /// <summary>Reads the length of the payload from a block header.</summary>
    public static int ReadPayloadLength(ReadOnlySpan<byte> header) {
        uint length = BinaryPrimitives.ReadUInt32BigEndian(header) & LengthMask;
        return length is > 0 and <= BlockSize ? (int)length : throw Damaged();
    }

    /// <summary>Decodes a block, which must have exactly the length of the destination.</summary>
    public void Decode(IBlockProtector protector, long index, bool isFinal, ReadOnlySpan<byte> header, ReadOnlySpan<byte> payload,
        ReadOnlySpan<byte> tag, Span<byte> destination, Span<byte> scratch) {
        uint flags = BinaryPrimitives.ReadUInt32BigEndian(header);
        bool isCompressed = (flags & CompressedFlag) != 0;
        if ((flags & FinalFlag) != 0 != isFinal || (!isCompressed && payload.Length != destination.Length)) {
            throw Damaged();
        }

        Span<byte> target = isCompressed ? scratch[..payload.Length] : destination;
        if (!protector.TryUnprotect(index, header, payload, tag, target)) {
            throw Damaged();
        }

        if (isCompressed && (compressor is null || !compressor.TryDecompress(target, destination, out int written) ||
                written != destination.Length)) {
            throw Damaged();
        }
    }

    private static DiskCorruptedException Damaged() {
        return new DiskCorruptedException("The contents are damaged or were changed outside FileBoxer.");
    }
}
