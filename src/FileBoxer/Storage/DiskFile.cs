using Microsoft.Win32.SafeHandles;

namespace FileBoxer.Storage;

/// <summary>Positional access to the disk file. It has no current position, so readers do not disturb each other.</summary>
internal sealed class DiskFile : IDisposable {
    private readonly SafeFileHandle _handle;

    private DiskFile(string path, SafeFileHandle handle, bool readOnly) {
        Path = path;
        _handle = handle;
        IsReadOnly = readOnly;
    }

    public string Path { get; }

    public bool IsReadOnly { get; }

    public long Length => RandomAccess.GetLength(_handle);

    public static DiskFile Open(string path, bool readOnly) {
        path = System.IO.Path.GetFullPath(path);
        return new DiskFile(path, File.OpenHandle(path, FileMode.Open, readOnly ? FileAccess.Read : FileAccess.ReadWrite,
            readOnly ? FileShare.Read : FileShare.None), readOnly);
    }

    public static DiskFile Create(string path, bool overwrite) {
        path = System.IO.Path.GetFullPath(path);
        return new DiskFile(path, File.OpenHandle(path, overwrite ? FileMode.Create : FileMode.CreateNew, FileAccess.ReadWrite,
            FileShare.None), false);
    }

    /// <summary>Fills the buffer, or fails if the file ends first.</summary>
    public void Read(long offset, Span<byte> buffer) {
        while (buffer.Length > 0) {
            int read = RandomAccess.Read(_handle, buffer, offset);
            if (read == 0) {
                throw new DiskCorruptedException("The virtual disk file is truncated.");
            }

            buffer = buffer[read..];
            offset += read;
        }
    }

    public void Write(long offset, ReadOnlySpan<byte> buffer) {
        RandomAccess.Write(_handle, buffer, offset);
    }

    public void SetLength(long length) {
        RandomAccess.SetLength(_handle, length);
    }

    /// <summary>Waits until everything written so far is safely stored.</summary>
    public void Flush() {
        RandomAccess.FlushToDisk(_handle);
    }

    public void Dispose() {
        _handle.Dispose();
    }
}
