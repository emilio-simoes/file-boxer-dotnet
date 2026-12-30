using System.Buffers;
using FileBoxer.Security;

namespace FileBoxer.Storage;

/// <summary>
/// Reads the original contents of a blob. It can seek: only the block that contains the requested position is decoded.
/// </summary>
internal sealed class BlobReadStream : Stream {
    private readonly Blob _blob;
    private readonly BlobStore _store;
    private readonly IBlockProtector _protector;
    private readonly long _blockCount;
    private readonly long[] _extentEnds;

    // The stored position of each block found so far. Positions depend on how well the previous blocks were compressed.
    private readonly List<long> _blockOffsets = [0];
    private readonly byte[] _block = ArrayPool<byte>.Shared.Rent(BlockFormat.BlockSize);
    private readonly byte[] _scratch = ArrayPool<byte>.Shared.Rent(BlockFormat.BlockSize);
    private readonly byte[] _stored = ArrayPool<byte>.Shared.Rent(BlockFormat.MaximumStoredSize);
    private long _currentBlock = -1;
    private Action? _onDispose;
    private bool _disposed;
    private long _position;

    public BlobReadStream(BlobStore store, Blob blob, Action? onDispose) {
        _store = store;
        _blob = blob;
        _onDispose = onDispose;
        _protector = store.Format.CreateProtector(blob.Salt);
        _blockCount = (blob.Length + BlockFormat.BlockSize - 1) / BlockFormat.BlockSize;
        _extentEnds = new long[blob.Extents.Count];
        long end = 0;
        for (int i = 0; i < _extentEnds.Length; i++) {
            end += blob.Extents[i].Count * store.ClusterSize;
            _extentEnds[i] = end;
        }
    }

    public override bool CanRead => !_disposed;

    public override bool CanSeek => !_disposed;

    public override bool CanWrite => false;

    public override long Length => _blob.Length;

    public override long Position {
        get => _position;
        set {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            _position = value;
        }
    }

    public override int Read(Span<byte> buffer) {
        ObjectDisposedException.ThrowIf(_disposed, this);
        int total = 0;
        while (buffer.Length > 0 && _position < Length) {
            long block = _position / BlockFormat.BlockSize;
            LoadBlock(block);
            int start = (int)(_position % BlockFormat.BlockSize);
            int count = Math.Min(buffer.Length, GetBlockLength(block) - start);
            _block.AsSpan(start, count).CopyTo(buffer);
            buffer = buffer[count..];
            _position += count;
            total += count;
        }

        return total;
    }

    public override int Read(byte[] buffer, int offset, int count) {
        ValidateBufferArguments(buffer, offset, count);
        return Read(buffer.AsSpan(offset, count));
    }

    public override long Seek(long offset, SeekOrigin origin) {
        long position = origin switch {
            SeekOrigin.Begin   => offset,
            SeekOrigin.Current => _position + offset,
            SeekOrigin.End     => Length + offset,
            _                  => throw new ArgumentOutOfRangeException(nameof(origin))
        };

        if (position < 0) {
            throw new IOException("Cannot seek before the start of the file.");
        }

        return _position = position;
    }

    public override void Flush() { }

    public override void SetLength(long value) {
        throw new NotSupportedException();
    }

    public override void Write(byte[] buffer, int offset, int count) {
        throw new NotSupportedException();
    }

    protected override void Dispose(bool disposing) {
        if (disposing && !_disposed) {
            _disposed = true;
            _protector.Dispose();
            ArrayPool<byte>.Shared.Return(_block, true);
            ArrayPool<byte>.Shared.Return(_scratch, true);
            ArrayPool<byte>.Shared.Return(_stored);
            Action? onDispose = _onDispose;
            _onDispose = null;
            onDispose?.Invoke();
        }

        base.Dispose(disposing);
    }

    private int GetBlockLength(long block) {
        return (int)Math.Min(BlockFormat.BlockSize, Length - block * BlockFormat.BlockSize);
    }

    private void LoadBlock(long block) {
        if (block == _currentBlock) {
            return;
        }

        _currentBlock = -1;
        while (_blockOffsets.Count <= block) {
            long offset = _blockOffsets[^1];
            _blockOffsets.Add(offset + BlockFormat.HeaderSize + ReadPayloadLength(offset) + _protector.TagSize);
        }

        long start = _blockOffsets[(int)block];
        int length = ReadPayloadLength(start);
        Span<byte> body = _stored.AsSpan(BlockFormat.HeaderSize, length + _protector.TagSize);
        ReadStored(start + BlockFormat.HeaderSize, body);
        _store.Format.Decode(_protector, block, block == _blockCount - 1, _stored.AsSpan(0, BlockFormat.HeaderSize), body[..length],
            body[length..], _block.AsSpan(0, GetBlockLength(block)), _scratch);

        _currentBlock = block;
    }

    private int ReadPayloadLength(long offset) {
        ReadStored(offset, _stored.AsSpan(0, BlockFormat.HeaderSize));
        return BlockFormat.ReadPayloadLength(_stored);
    }

    private void ReadStored(long offset, Span<byte> buffer) {
        if (offset + buffer.Length > _blob.StoredLength) {
            throw new DiskCorruptedException("The contents are damaged or were changed outside FileBoxer.");
        }

        while (buffer.Length > 0) {
            int index = Array.BinarySearch(_extentEnds, offset + 1);
            index = index < 0 ? ~index : index;
            long extentStart = index == 0 ? 0 : _extentEnds[index - 1];
            int count = (int)Math.Min(buffer.Length, _extentEnds[index] - offset);
            _store.File.Read(_store.GetOffset(_blob.Extents[index].Start) + offset - extentStart, buffer[..count]);
            buffer = buffer[count..];
            offset += count;
        }
    }
}
