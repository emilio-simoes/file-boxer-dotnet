using System.Buffers.Binary;
using System.Numerics;

namespace FileBoxer.Security;

/// <summary>Detects accidental corruption in disks that are not encrypted, with a hardware-accelerated CRC-32C.</summary>
internal sealed class ChecksumProtectorFactory : IBlockProtectorFactory {
    private static readonly ChecksumProtector Instance = new();

    public IBlockProtector Create(ReadOnlySpan<byte> salt) {
        return Instance;
    }

    public void Dispose() { }

    public static uint Compute(ReadOnlySpan<byte> data, uint seed = uint.MaxValue) {
        uint crc = seed;
        while (data.Length >= sizeof(ulong)) {
            crc = BitOperations.Crc32C(crc, BinaryPrimitives.ReadUInt64LittleEndian(data));
            data = data[sizeof(ulong)..];
        }

        foreach (byte value in data) {
            crc = BitOperations.Crc32C(crc, value);
        }

        return crc;
    }

    private sealed class ChecksumProtector : IBlockProtector {
        public int TagSize => sizeof(uint);

        public void Protect(long index, ReadOnlySpan<byte> associatedData, ReadOnlySpan<byte> source, Span<byte> destination,
            Span<byte> tag) {
            source.CopyTo(destination);
            BinaryPrimitives.WriteUInt32BigEndian(tag, Checksum(index, associatedData, source));
        }

        public bool TryUnprotect(long index, ReadOnlySpan<byte> associatedData, ReadOnlySpan<byte> source, ReadOnlySpan<byte> tag,
            Span<byte> destination) {
            if (BinaryPrimitives.ReadUInt32BigEndian(tag) != Checksum(index, associatedData, source)) {
                return false;
            }

            source.CopyTo(destination);
            return true;
        }

        public void Dispose() { }

        private static uint Checksum(long index, ReadOnlySpan<byte> associatedData, ReadOnlySpan<byte> source) {
            Span<byte> position = stackalloc byte[sizeof(long)];
            BinaryPrimitives.WriteInt64BigEndian(position, index);
            return Compute(source, Compute(associatedData, Compute(position)));
        }
    }
}
