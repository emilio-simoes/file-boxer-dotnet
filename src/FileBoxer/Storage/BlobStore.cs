using System.Buffers;
using System.Security.Cryptography;

namespace FileBoxer.Storage;

/// <summary>Writes and reads blobs in the clusters of a disk file.</summary>
internal sealed class BlobStore(DiskFile file, int clusterSize, BlockFormat format) {
    public DiskFile File { get; } = file;

    public int ClusterSize { get; } = clusterSize;

    public BlockFormat Format { get; } = format;

    /// <summary>Stores everything that is left in a stream. Empty contents need no blob and return null.</summary>
    /// <param name="source">The stream to read.</param>
    /// <param name="allocator">Where to get the clusters from.</param>
    /// <param name="maximumLength">The maximum length of the disk file.</param>
    /// <param name="onProgress">Called with the number of bytes stored each time.</param>
    /// <param name="cancellationToken">Cancels the operation, releasing the clusters.</param>
    public Blob? Write(Stream source, ClusterAllocator allocator, long maximumLength, Action<int>? onProgress,
        CancellationToken cancellationToken) {
        byte[] current = ArrayPool<byte>.Shared.Rent(BlockFormat.BlockSize);
        byte[] next = ArrayPool<byte>.Shared.Rent(BlockFormat.BlockSize);
        byte[] scratch = ArrayPool<byte>.Shared.Rent(BlockFormat.BlockSize);
        byte[] encoded = ArrayPool<byte>.Shared.Rent(BlockFormat.MaximumStoredSize);
        long limit = Math.Max(0, (maximumLength - DiskHeader.ReservedLength) / ClusterSize);
        ClusterWriter writer = new(File, ClusterSize, allocator, limit, maximumLength);
        try {
            int count = FillBlock(source, current);
            if (count == 0) {
                return null;
            }

            byte[] salt = RandomNumberGenerator.GetBytes(Blob.SaltSize);
            using Security.IBlockProtector protector = Format.CreateProtector(salt);
            long length = 0;
            long storedLength = 0;
            bool isCompressed = false;
            for (long index = 0; count > 0; index++) {
                cancellationToken.ThrowIfCancellationRequested();
                // The last block is marked, so a truncated blob is always noticed.
                int nextCount = count == BlockFormat.BlockSize ? FillBlock(source, next) : 0;
                int size = Format.Encode(protector, index, nextCount == 0, current.AsSpan(0, count), encoded, scratch, out bool compressed);
                writer.Write(encoded.AsSpan(0, size));
                isCompressed |= compressed;
                length += count;
                storedLength += size;
                onProgress?.Invoke(count);
                (current, next, count) = (next, current, nextCount);
            }

            writer.Complete();
            return new Blob(salt, length, storedLength, isCompressed, writer.Extents);
        } catch {
            allocator.Release(writer.Extents);
            throw;
        } finally {
            writer.Dispose();
            // The buffers held file contents, which must not leak to other users of the pool.
            ArrayPool<byte>.Shared.Return(current, true);
            ArrayPool<byte>.Shared.Return(next, true);
            ArrayPool<byte>.Shared.Return(scratch, true);
            ArrayPool<byte>.Shared.Return(encoded);
        }
    }

    /// <summary>Stores a small amount of data in a single piece, ignoring the maximum length of the disk.</summary>
    public Blob WriteContiguous(Stream source, ClusterAllocator allocator) {
        byte[] block = new byte[BlockFormat.BlockSize];
        byte[] scratch = new byte[BlockFormat.BlockSize];
        byte[] encoded = new byte[BlockFormat.MaximumStoredSize];
        byte[] salt = RandomNumberGenerator.GetBytes(Blob.SaltSize);
        using Security.IBlockProtector protector = Format.CreateProtector(salt);
        using MemoryStream stored = new();
        bool isCompressed = false;
        for (long index = 0; source.Position < source.Length; index++) {
            int count = FillBlock(source, block);
            bool isFinal = source.Position == source.Length;
            int size = Format.Encode(protector, index, isFinal, block.AsSpan(0, count), encoded, scratch, out bool compressed);
            stored.Write(encoded, 0, size);
            isCompressed |= compressed;
        }

        long storedLength = stored.Length;
        Extent extent = allocator.AllocateContiguous((storedLength + ClusterSize - 1) / ClusterSize);
        stored.SetLength(extent.Count * ClusterSize);
        File.Write(GetOffset(extent.Start), stored.GetBuffer().AsSpan(0, (int)stored.Length));
        return new Blob(salt, source.Length, storedLength, isCompressed, [extent]);
    }

    /// <summary>Copies the stored form of a blob to another disk file, in a single piece.</summary>
    public Extent CopyTo(Blob blob, DiskFile destination, ClusterAllocator allocator, CancellationToken cancellationToken) {
        Extent target = allocator.AllocateContiguous(blob.ClusterCount);
        long position = GetOffset(target.Start);
        byte[] buffer = ArrayPool<byte>.Shared.Rent(1024 * 1024);
        try {
            foreach (Extent extent in blob.Extents) {
                long offset = GetOffset(extent.Start);
                for (long remaining = extent.Count * ClusterSize; remaining > 0;) {
                    cancellationToken.ThrowIfCancellationRequested();
                    int count = (int)Math.Min(remaining, buffer.Length);
                    File.Read(offset, buffer.AsSpan(0, count));
                    destination.Write(position, buffer.AsSpan(0, count));
                    offset += count;
                    position += count;
                    remaining -= count;
                }
            }
        } finally {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        return target;
    }

    public Stream OpenRead(Blob blob, Action? onDispose = null) {
        return new BlobReadStream(this, blob, onDispose);
    }

    public long GetOffset(long cluster) {
        return DiskHeader.ReservedLength + cluster * ClusterSize;
    }

    private static int FillBlock(Stream source, byte[] buffer) {
        return source.ReadAtLeast(buffer.AsSpan(0, BlockFormat.BlockSize), BlockFormat.BlockSize, false);
    }
}
