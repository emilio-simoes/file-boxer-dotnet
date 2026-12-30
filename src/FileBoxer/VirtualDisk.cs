using System.Diagnostics.CodeAnalysis;
using FileBoxer.FileSystem;
using FileBoxer.Maintenance;
using FileBoxer.Search;
using FileBoxer.Security;
using FileBoxer.Storage;
using FileBoxer.Transfer;

namespace FileBoxer;

/// <summary>A file system stored in a single file, optionally compressed and encrypted. This is the entry point of the library.</summary>
/// <remarks>
/// <para>
/// Changes are saved atomically: if the program or the computer stops in the middle of an operation, the disk keeps its previous state.
/// </para>
/// <para>
/// A disk can be used from several threads, one operation at a time. While it is open for writing, no other process can open it.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// using VirtualDisk disk = VirtualDisk.Create("private.fbox", new VirtualDiskOptions {
///     Compression = CompressionType.Zstandard,
///     Encryption = EncryptionType.Aes256Gcm,
///     Password = "correct horse battery staple"
/// });
///
/// disk.Files.WriteAllText("/notes/today.txt", "Hello!");
/// disk.Transfer.Import(["/home/me/photos"], "/");
/// foreach (VirtualEntry photo in disk.Finder.Find(new SearchQuery("*.jpg"))) {
///     Console.WriteLine(photo.Path);
/// }
/// </code>
/// </example>
public sealed class VirtualDisk : IDisposable {
    /// <summary>The usual extension of virtual disk files.</summary>
    public const string FileExtension = ".fbox";

    /// <summary>The maximum length of <see cref="ApplicationData"/>, in bytes.</summary>
    public const int MaximumApplicationDataLength = 4096;

    private readonly DiskSession _session;

    private VirtualDisk(DiskSession session) {
        _session = session;
        _session.Changed += change => Changed?.Invoke(this, change);
        FileTree tree = new(session);
        Files = new VirtualFileSystem(session, tree);
        RecycleBin = new RecycleBin(session, tree);
        Transfer = new FileTransfer(session, tree);
        Finder = new FileFinder(session, tree);
        Maintenance = new DiskMaintenance(session);
    }

    /// <summary>
    /// Occurs after a change to the files and directories is saved, on the thread that made it. Changes made in a transaction are
    /// reported when it is committed.
    /// </summary>
    public event EventHandler<DiskChangedEventArgs>? Changed;

    /// <summary>Gets the files and directories.</summary>
    public IVirtualFileSystem Files { get; }

    /// <summary>Gets the recycle bin.</summary>
    public IRecycleBin RecycleBin { get; }

    /// <summary>Gets the operations that import files from the host and export files to it.</summary>
    public IFileTransfer Transfer { get; }

    /// <summary>Gets the search operations.</summary>
    public IFileFinder Finder { get; }

    /// <summary>Gets the maintenance operations.</summary>
    public IDiskMaintenance Maintenance { get; }

    /// <summary>Gets a value indicating whether the disk was opened only for reading.</summary>
    public bool IsReadOnly => _session.File.IsReadOnly;

    /// <summary>Gets the current information about the disk.</summary>
    public VirtualDiskInfo Info => _session.Read(() => {
        List<Blob> blobs = [.. _session.State.Blobs()];
        return new VirtualDiskInfo {
            Id = _session.Header.Id,
            Label = _session.State.Label,
            Owner = _session.State.Owner,
            Location = _session.File.Path,
            CreatedOn = _session.Header.CreatedOn,
            Version = DiskHeader.CurrentVersion,
            ClusterSize = _session.Header.ClusterSize,
            Compression = _session.Header.Compression,
            Encryption = _session.Header.Encryption,
            Length = _session.File.Length,
            MaximumLength = _session.State.MaximumLength,
            UsedSpace = DiskHeader.ReservedLength + _session.Allocator.Used * _session.Blobs.ClusterSize,
            Fragmentation = blobs.Count == 0 ? 0 : (double)blobs.Count(blob => blob.Extents.Count > 1) / blobs.Count
        };
    });

    /// <summary>
    /// Gets or sets a small amount of data that applications can use for their own purposes. FileBoxer does not use it.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The data is longer than <see cref="MaximumApplicationDataLength"/>.</exception>
    public ReadOnlyMemory<byte> ApplicationData {
        get => _session.Read(() => _session.State.ApplicationData.ToArray());
        set {
            ArgumentOutOfRangeException.ThrowIfGreaterThan(value.Length, MaximumApplicationDataLength, nameof(value));
            _session.Change(() => _session.State.ApplicationData = value.ToArray());
        }
    }

    /// <summary>Creates a virtual disk and opens it.</summary>
    /// <param name="path">The path of the disk file. By convention, its extension is <see cref="FileExtension"/>.</param>
    /// <param name="options">The options, or <see langword="null"/> for the default ones.</param>
    /// <returns>The new disk.</returns>
    /// <exception cref="HostFileExistsException">The file exists and <see cref="VirtualDiskOptions.Overwrite"/> is not set.</exception>
    /// <exception cref="InvalidPasswordException">The disk is encrypted, but there is no password.</exception>
    /// <exception cref="ArgumentException">One of the options is not valid.</exception>
    public static VirtualDisk Create(string path, VirtualDiskOptions? options = null) {
        ArgumentException.ThrowIfNullOrEmpty(path);
        return new VirtualDisk(DiskSession.Create(path, options ?? new VirtualDiskOptions()));
    }

    /// <summary>Opens a virtual disk.</summary>
    /// <param name="path">The path of the disk file.</param>
    /// <param name="password">The password. It is ignored if the disk is not encrypted.</param>
    /// <param name="readOnly">
    /// Whether the disk is opened only for reading. Several processes can read the same disk at the same time.
    /// </param>
    /// <param name="timeProvider">The clock that provides the dates of the entries, or <see langword="null"/> for the system clock.</param>
    /// <returns>The disk.</returns>
    /// <exception cref="FileNotFoundException">The file does not exist.</exception>
    /// <exception cref="IOException">The file is in use.</exception>
    /// <exception cref="InvalidDiskFormatException">The file is not a virtual disk.</exception>
    /// <exception cref="UnsupportedDiskVersionException">The disk was created by an incompatible version.</exception>
    /// <exception cref="InvalidPasswordException">The disk is encrypted and the password is missing or wrong.</exception>
    /// <exception cref="DiskCorruptedException">The disk is damaged.</exception>
    public static VirtualDisk Open(string path, string? password = null, bool readOnly = false, TimeProvider? timeProvider = null) {
        ArgumentException.ThrowIfNullOrEmpty(path);
        return new VirtualDisk(DiskSession.Open(path, password, readOnly, timeProvider ?? TimeProvider.System));
    }

    /// <summary>Reads the information that is available without a password.</summary>
    /// <param name="path">The path of the disk file.</param>
    /// <returns>The header of the disk.</returns>
    /// <exception cref="InvalidDiskFormatException">The file is not a virtual disk.</exception>
    /// <exception cref="UnsupportedDiskVersionException">The disk was created by an incompatible version.</exception>
    public static VirtualDiskHeader ReadHeader(string path) {
        ArgumentException.ThrowIfNullOrEmpty(path);
        using DiskFile file = DiskFile.Open(path, true);
        DiskHeader header = DiskHeader.Read(file);
        return new VirtualDiskHeader(header.Id, header.CreatedOn, header.ClusterSize, header.Compression, header.Encryption);
    }

    /// <summary>Checks whether a file is a virtual disk that this version can open.</summary>
    /// <param name="path">The path of the file.</param>
    /// <param name="header">The header of the disk, if the file is one.</param>
    /// <returns><see langword="true"/> if the file exists, can be read and is a virtual disk.</returns>
    public static bool TryReadHeader(string? path, [NotNullWhen(true)] out VirtualDiskHeader? header) {
        try {
            header = File.Exists(path) ? ReadHeader(path) : null;
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
            header = null;
        }

        return header is not null;
    }

    /// <summary>
    /// Starts a group of changes that are saved together. It is much faster than saving each change of a large group on its own.
    /// </summary>
    /// <returns>
    /// The transaction. Call <see cref="DiskTransaction.Commit"/> to save the changes. Disposing of it without that undoes all of them.
    /// </returns>
    /// <exception cref="InvalidDiskOperationException">Another transaction is in progress, or the disk is read-only.</exception>
    /// <example>
    /// <code>
    /// using DiskTransaction transaction = disk.BeginTransaction();
    /// disk.Files.CreateDirectory("/2024");
    /// disk.Files.Move("/january", "/2024/january");
    /// transaction.Commit();
    /// </code>
    /// </example>
    public DiskTransaction BeginTransaction() {
        _session.BeginTransaction();
        return new DiskTransaction(_session);
    }

    /// <summary>Changes the label of the disk.</summary>
    /// <param name="label">The new label.</param>
    public void SetLabel(string label) {
        ArgumentNullException.ThrowIfNull(label);
        _session.Change(() => _session.State.Label = label);
    }

    /// <summary>Changes the maximum length of the disk file.</summary>
    /// <param name="maximumLength">The new maximum, in bytes.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The value is less than the space in use, or than <see cref="VirtualDiskOptions.MinimumMaximumLength"/>.
    /// </exception>
    public void SetMaximumLength(long maximumLength) {
        ArgumentOutOfRangeException.ThrowIfLessThan(maximumLength, Math.Max(Info.UsedSpace, VirtualDiskOptions.MinimumMaximumLength));
        _session.Change(() => _session.State.MaximumLength = maximumLength);
    }

    /// <summary>Changes the password of an encrypted disk. The contents do not need to be encrypted again.</summary>
    /// <remarks>
    /// Anyone who has an older copy of the disk file, such as a backup, can still open that copy with the previous password.
    /// </remarks>
    /// <param name="currentPassword">The current password.</param>
    /// <param name="newPassword">The new password.</param>
    /// <exception cref="InvalidPasswordException">The current password is wrong, or the new one is empty.</exception>
    /// <exception cref="InvalidDiskOperationException">The disk is not encrypted.</exception>
    public void ChangePassword(string currentPassword, string newPassword) {
        _session.ChangePassword(currentPassword, newPassword);
    }

    /// <summary>Closes the disk. Changes that belong to an unfinished transaction are lost.</summary>
    public void Dispose() {
        _session.Dispose();
    }
}
