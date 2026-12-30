using System.Buffers;

namespace FileBoxer.Storage;

/// <summary>Collects data and writes it in large pieces, allocating clusters along the way.</summary>
internal sealed class ClusterWriter(DiskFile file, int clusterSize, ClusterAllocator allocator, long limit, long maximumLength) :
    IDisposable {
    // A multiple of every cluster size.
    private const int BufferSize = 1024 * 1024;

    private readonly byte[] _buffer = ArrayPool<byte>.Shared.Rent(BufferSize);
    private readonly List<Extent> _extents = [];
    private int _count;

    public IReadOnlyList<Extent> Extents => _extents;

    public void Write(ReadOnlySpan<byte> data) {
        while (data.Length > 0) {
            int count = Math.Min(data.Length, BufferSize - _count);
            data[..count].CopyTo(_buffer.AsSpan(_count));
            data = data[count..];
            _count += count;
            if (_count == BufferSize) {
                Flush();
            }
        }
    }

    public void Complete() {
        if (_count > 0) {
            int length = (_count + clusterSize - 1) / clusterSize * clusterSize;
            _buffer.AsSpan(_count, length - _count).Clear();
            _count = length;
            Flush();
        }
    }

    public void Dispose() {
        ArrayPool<byte>.Shared.Return(_buffer);
    }

    private void Flush() {
        long previousEnd = _extents.Count > 0 ? _extents[^1].End : -1;
        List<Extent> extents = allocator.Allocate(_count / clusterSize, limit, previousEnd) ?? throw new DiskFullException(maximumLength);
        int position = 0;
        foreach (Extent extent in extents) {
            if (_extents.Count > 0 && _extents[^1].End == extent.Start) {
                _extents[^1] = new Extent(_extents[^1].Start, _extents[^1].Count + extent.Count);
            } else {
                _extents.Add(extent);
            }
        }

        foreach (Extent extent in extents) {
            int length = (int)(extent.Count * clusterSize);
            file.Write(DiskHeader.ReservedLength + extent.Start * clusterSize, _buffer.AsSpan(position, length));
            position += length;
        }

        _count = 0;
    }
}
