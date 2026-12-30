using FileBoxer.FileSystem;

namespace FileBoxer;

/// <summary>A group of changes that are saved together. See <see cref="VirtualDisk.BeginTransaction"/>.</summary>
/// <remarks>If an operation fails in the middle of a transaction, dispose of the transaction instead of committing it.</remarks>
public sealed class DiskTransaction : IDisposable {
    private DiskSession? _session;

    internal DiskTransaction(DiskSession session) {
        _session = session;
    }

    /// <summary>Saves all the changes. If this fails, all of them are undone.</summary>
    /// <exception cref="ObjectDisposedException">The transaction already ended.</exception>
    public void Commit() {
        ObjectDisposedException.ThrowIf(_session is null, this);
        End(true);
    }

    /// <summary>Undoes the changes, unless they were committed.</summary>
    public void Dispose() {
        End(false);
    }

    private void End(bool commit) {
        DiskSession? session = _session;
        _session = null;
        session?.EndTransaction(commit);
    }
}
