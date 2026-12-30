using System.Security.Cryptography;
using FileBoxer.Compression;
using FileBoxer.Security;
using FileBoxer.Storage;

namespace FileBoxer.FileSystem;

/// <summary>
/// An open disk file and its in-memory state. It serialises access, saves changes atomically and undoes them if something fails.
/// </summary>
internal sealed class DiskSession : IDisposable {
    private readonly Lock _lock = new();
    private readonly IBlockProtectorFactory _protectors;
    private readonly BlockFormat _format;
    private readonly List<DiskChangedEventArgs> _changes = [];

    // Contents that are being read. Their clusters cannot be reused, even if the file is deleted.
    private readonly Dictionary<Blob, int> _openBlobs = [];

    private HashSet<Blob> _knownBlobs = [];
    private Superblock? _superblock;
    private Blob? _stateBlob;
    private DiskState? _state;
    private bool _inTransaction;
    private bool _disposed;

    private DiskSession(DiskFile file, DiskHeader header, byte[]? masterKey, TimeProvider timeProvider) {
        Header = header;
        TimeProvider = timeProvider;
        _protectors = masterKey is null ? new ChecksumProtectorFactory() : new AeadProtectorFactory(header.Encryption, masterKey);
        _format = new BlockFormat(Compressors.Create(header.Compression), _protectors);
        Blobs = new BlobStore(file, (int)header.ClusterSize, _format);
        Allocator = new ClusterAllocator([]);
    }

    public event Action<DiskChangedEventArgs>? Changed;

    public DiskHeader Header { get; }

    public TimeProvider TimeProvider { get; }

    public BlobStore Blobs { get; private set; }

    public ClusterAllocator Allocator { get; private set; }

    public DiskState State => _state ?? throw new InvalidOperationException("The virtual disk is no longer usable after a failure.");

    public DiskFile File => Blobs.File;

    public DateTimeOffset Now => TimeProvider.GetUtcNow();

    public static DiskSession Create(string path, VirtualDiskOptions options) {
        options.Validate();
        path = Path.GetFullPath(path);
        if (!options.Overwrite && System.IO.File.Exists(path)) {
            throw new HostFileExistsException(path);
        }

        DiskHeader header = new(Guid.NewGuid(), options.TimeProvider.GetUtcNow(), options.ClusterSize, options.Compression,
            options.Encryption);

        byte[] headerBytes = header.ToBytes();
        byte[]? masterKey = null;
        KeySlot? key = null;
        if (options.Encryption != EncryptionType.None) {
            masterKey = RandomNumberGenerator.GetBytes(AeadProtectorFactory.KeySize);
            key = KeySlot.Create(masterKey, options.Password!, options.KeyDerivationIterations, headerBytes);
        }

        // The disk is only given its final name when it is complete.
        string temporary = TemporaryFile.GetPathFor(path);
        try {
            using (DiskSession session = new(DiskFile.Create(temporary, false), header, masterKey?.ToArray(), options.TimeProvider)) {
                session.File.SetLength(DiskHeader.ReservedLength);
                session.File.Write(0, headerBytes);
                session._superblock = new Superblock(0, 0, 0, 0, 0, new byte[Blob.SaltSize], key);
                session._state = new DiskState {
                    Label = options.Label ?? Path.GetFileNameWithoutExtension(path),
                    Owner = options.Owner,
                    MaximumLength = options.MaximumLength,
                    Root = session.CreateRoot(options.Owner)
                };

                session.Commit();
            }

            System.IO.File.Move(temporary, path, options.Overwrite);
        } catch {
            TemporaryFile.TryDelete(temporary);
            throw;
        }

        return Open(DiskFile.Open(path, false), masterKey, null, options.TimeProvider);
    }

    public static DiskSession Open(string path, string? password, bool readOnly, TimeProvider timeProvider) {
        return Open(DiskFile.Open(path, readOnly), null, password, timeProvider);
    }

    private static DiskSession Open(DiskFile file, byte[]? masterKey, string? password, TimeProvider timeProvider) {
        DiskSession? session = null;
        try {
            DiskHeader header = DiskHeader.Read(file);
            Superblock superblock = Superblock.ReadCurrent(file);
            if (header.Encryption != EncryptionType.None && masterKey is null) {
                KeySlot key = superblock.Key ?? throw new DiskCorruptedException("The key information of the virtual disk is missing.");
                masterKey = key.Unwrap(password, header.ToBytes());
            }

            session = new DiskSession(file, header, masterKey, timeProvider) { _superblock = superblock };
            session.Load();
            return session;
        } catch {
            session?.Dispose();
            file.Dispose();
            throw;
        }
    }

    /// <summary>Runs an operation that does not change the disk.</summary>
    public T Read<T>(Func<T> operation) {
        lock (_lock) {
            ObjectDisposedException.ThrowIf(_disposed, typeof(VirtualDisk));
            return operation();
        }
    }

    /// <summary>Runs an operation that changes the disk and saves the result, or undoes everything if it fails.</summary>
    public T Change<T>(Func<T> operation) {
        T result;
        lock (_lock) {
            EnsureWritable();
            if (_inTransaction) {
                return operation();
            }

            try {
                result = operation();
                Commit();
            } catch {
                Rollback();
                throw;
            }
        }

        RaiseChanges();
        return result;
    }

    public void Change(Action operation) {
        Change(() => {
            operation();
            return true;
        });
    }

    /// <summary>Notes a change, to be reported after it is saved.</summary>
    public void Report(DiskChange change, DiskPath path, DiskPath? newPath = null) {
        _changes.Add(new DiskChangedEventArgs(change, path, newPath));
    }

    public void BeginTransaction() {
        lock (_lock) {
            EnsureWritable();
            if (_inTransaction) {
                throw new InvalidDiskOperationException("A transaction is already in progress.");
            }

            _inTransaction = true;
        }
    }

    public void EndTransaction(bool commit) {
        lock (_lock) {
            if (!_inTransaction) {
                return;
            }

            _inTransaction = false;
            if (_disposed) {
                return;
            }

            if (!commit) {
                Rollback();
                return;
            }

            try {
                Commit();
            } catch {
                Rollback();
                throw;
            }
        }

        RaiseChanges();
    }

    public Stream OpenRead(Blob blob) {
        _openBlobs[blob] = _openBlobs.GetValueOrDefault(blob) + 1;
        return Blobs.OpenRead(blob, () => {
            lock (_lock) {
                if (--_openBlobs[blob] == 0) {
                    _openBlobs.Remove(blob);
                }
            }
        });
    }

    public void ChangePassword(string currentPassword, string newPassword) {
        lock (_lock) {
            EnsureWritable();
            EnsureNoTransaction();
            KeySlot current = _superblock!.Key ?? throw new InvalidDiskOperationException("The virtual disk is not encrypted.");
            if (string.IsNullOrEmpty(newPassword)) {
                throw new InvalidPasswordException("The new password cannot be empty.", true);
            }

            byte[] header = Header.ToBytes();
            byte[] masterKey = current.Unwrap(currentPassword, header);
            try {
                int iterations = Math.Max(current.Iterations, KeySlot.DefaultIterations);
                _superblock = _superblock with { Key = KeySlot.Create(masterKey, newPassword, iterations, header) };
                // Both superblocks must be replaced, or the previous password would still work with the older one.
                Commit();
                Commit();
            } catch {
                _superblock = Superblock.ReadCurrent(File);
                Rollback();
                throw;
            } finally {
                CryptographicOperations.ZeroMemory(masterKey);
            }
        }
    }

    /// <summary>Removes every entry, keeping the label and the other settings.</summary>
    public void Format() {
        Change(() => {
            EnsureNoTransaction();
            State.Root = CreateRoot(State.Owner);
            State.RecycleBin.Clear();
            Report(DiskChange.Formatted, DiskPath.Root);
        });
    }

    /// <summary>Rewrites the disk file with every blob in one piece. Contents are copied in their stored form, never decrypted.</summary>
    public void Defragment(Action<long, long>? onProgress, CancellationToken cancellationToken) {
        lock (_lock) {
            EnsureWritable();
            EnsureNoTransaction();
            if (_openBlobs.Count > 0) {
                throw new InvalidDiskOperationException("The virtual disk cannot be defragmented while its files are being read.");
            }

            string path = File.Path;
            string temporary = TemporaryFile.GetPathFor(path);
            List<(Blob Blob, IReadOnlyList<Extent> Previous)> moved = [];
            BlobStore previousStore = Blobs;
            ClusterAllocator previousAllocator = Allocator;
            Superblock previousSuperblock = _superblock!;
            Blob? previousStateBlob = _stateBlob;
            try {
                using (DiskFile target = DiskFile.Create(temporary, false)) {
                    target.SetLength(DiskHeader.ReservedLength);
                    target.Write(0, Header.ToBytes());
                    ClusterAllocator allocator = new([]);
                    List<Blob> blobs = [.. State.Blobs()];
                    long total = blobs.Sum(blob => blob.ClusterCount) * Blobs.ClusterSize;
                    long completed = 0;
                    List<(Blob Blob, Extent Extent)> placements = [];
                    foreach (Blob blob in blobs) {
                        placements.Add((blob, previousStore.CopyTo(blob, target, allocator, cancellationToken)));
                        completed += blob.ClusterCount * Blobs.ClusterSize;
                        onProgress?.Invoke(completed, total);
                    }

                    foreach ((Blob blob, Extent extent) in placements) {
                        moved.Add((blob, blob.Extents));
                        blob.Extents = [extent];
                    }

                    Blobs = new BlobStore(target, previousStore.ClusterSize, _format);
                    Allocator = allocator;
                    _stateBlob = null;
                    Commit();
                }

                TemporaryFile.CopyPermissions(path, temporary);
                previousStore.File.Dispose();
                System.IO.File.Move(temporary, path, true);
                Blobs = new BlobStore(DiskFile.Open(path, false), previousStore.ClusterSize, _format);
            } catch {
                foreach ((Blob blob, IReadOnlyList<Extent> extents) in moved) {
                    blob.Extents = extents;
                }

                TemporaryFile.TryDelete(temporary);
                Allocator = previousAllocator;
                _superblock = previousSuperblock;
                _stateBlob = previousStateBlob;
                Blobs = System.IO.File.Exists(path) ? Reopen(previousStore) : previousStore;
                throw;
            }
        }
    }

    public void Dispose() {
        lock (_lock) {
            if (_disposed) {
                return;
            }

            _disposed = true;
            File.Dispose();
            _protectors.Dispose();
        }
    }

    private BlobStore Reopen(BlobStore store) {
        store.File.Dispose();
        return new BlobStore(DiskFile.Open(store.File.Path, false), store.ClusterSize, _format);
    }

    private DirectoryNode CreateRoot(string owner) {
        DateTimeOffset now = Now;
        return new DirectoryNode { Name = "", Owner = owner, CreatedOn = now, ModifiedOn = now, AccessedOn = now };
    }

    private void EnsureWritable() {
        ObjectDisposedException.ThrowIf(_disposed, typeof(VirtualDisk));
        if (File.IsReadOnly) {
            throw new InvalidDiskOperationException("The virtual disk was opened as read-only.");
        }
    }

    private void EnsureNoTransaction() {
        if (_inTransaction) {
            throw new InvalidDiskOperationException("This operation is not possible during a transaction.");
        }
    }

    private void Load() {
        Superblock superblock = _superblock!;
        Extent extent = new(superblock.MetadataStart, superblock.MetadataClusters);
        if (extent.Start < 0 || extent.Count <= 0 || superblock.MetadataLength <= 0) {
            throw new DiskCorruptedException("The virtual disk has no valid file system.");
        }

        Blob stateBlob = new(superblock.MetadataSalt, superblock.MetadataLength, superblock.MetadataStoredLength, false, [extent]);
        DiskState state;
        using (BufferedStream stream = new(Blobs.OpenRead(stateBlob))) {
            state = DiskStateSerializer.Read(stream);
        }

        HashSet<Blob> known = [.. state.Blobs(), .. _openBlobs.Keys];
        ClusterAllocator allocator = new(known.SelectMany(blob => blob.Extents).Append(extent));
        if (Blobs.GetOffset(allocator.End) > File.Length) {
            throw new DiskCorruptedException("The virtual disk file is truncated.");
        }

        _stateBlob = stateBlob;
        _state = state;
        _knownBlobs = known;
        Allocator = allocator;
    }

    /// <summary>
    /// Saves the state in unused clusters and then switches to it by writing a single small block. An interruption at any point
    /// leaves the previous state or the new one, never something in between.
    /// </summary>
    private void Commit() {
        HashSet<Blob> live = [.. State.Blobs(), .. _openBlobs.Keys];
        foreach (Blob unused in _knownBlobs.Where(blob => !live.Contains(blob))) {
            Allocator.Release(unused.Extents);
        }

        using MemoryStream stream = new();
        DiskStateSerializer.Write(State, stream);
        stream.Position = 0;
        Blob stateBlob = Blobs.WriteContiguous(stream, Allocator);
        if (_stateBlob is not null) {
            Allocator.Release(_stateBlob.Extents);
        }

        File.Flush();
        Superblock superblock = new(_superblock!.Sequence + 1, stateBlob.Extents[0].Start, stateBlob.Extents[0].Count, stateBlob.Length,
            stateBlob.StoredLength, stateBlob.Salt, _superblock.Key);

        superblock.Write(File);
        File.Flush();

        _superblock = superblock;
        _stateBlob = stateBlob;
        _knownBlobs = live;
        Allocator.CompleteCommit();
        long length = Blobs.GetOffset(Allocator.End);
        if (File.Length > length) {
            File.SetLength(length);
        }
    }

    private void Rollback() {
        _changes.Clear();
        _state = null;
        Load();
    }

    private void RaiseChanges() {
        DiskChangedEventArgs[] changes;
        lock (_lock) {
            changes = [.. _changes];
            _changes.Clear();
        }

        foreach (DiskChangedEventArgs change in changes) {
            Changed?.Invoke(change);
        }
    }
}
