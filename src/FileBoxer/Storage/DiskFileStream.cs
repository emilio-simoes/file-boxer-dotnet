namespace FileBoxer.Storage;

/// <summary>Reads a disk file from start to end as a stream.</summary>
internal sealed class DiskFileStream(DiskFile file) : Stream {
    private readonly long _length = file.Length;

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => _length;

    public override long Position { get; set; }

    public override int Read(byte[] buffer, int offset, int count) {
        ValidateBufferArguments(buffer, offset, count);
        count = (int)Math.Min(count, _length - Position);
        file.Read(Position, buffer.AsSpan(offset, count));
        Position += count;
        return count;
    }

    public override void Flush() { }

    public override long Seek(long offset, SeekOrigin origin) {
        throw new NotSupportedException();
    }

    public override void SetLength(long value) {
        throw new NotSupportedException();
    }

    public override void Write(byte[] buffer, int offset, int count) {
        throw new NotSupportedException();
    }
}
