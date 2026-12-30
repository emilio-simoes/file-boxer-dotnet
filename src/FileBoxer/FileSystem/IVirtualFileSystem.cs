namespace FileBoxer.FileSystem;

/// <summary>Reads and changes the files and directories of a virtual disk.</summary>
/// <remarks>
/// Every method that changes something either completes and is saved, or fails and leaves the disk as it was.
/// Use <see cref="VirtualDisk.BeginTransaction"/> to save many changes together.
/// </remarks>
public interface IVirtualFileSystem {
    /// <summary>Checks whether a file or directory exists. Hidden entries count too.</summary>
    /// <param name="path">The path to check.</param>
    /// <returns><see langword="true"/> if something exists at the path.</returns>
    bool Exists(DiskPath path);

    /// <summary>Checks whether a file exists.</summary>
    /// <param name="path">The path to check.</param>
    /// <returns><see langword="true"/> if there is a file at the path.</returns>
    bool FileExists(DiskPath path);

    /// <summary>Checks whether a directory exists.</summary>
    /// <param name="path">The path to check.</param>
    /// <returns><see langword="true"/> if there is a directory at the path.</returns>
    bool DirectoryExists(DiskPath path);

    /// <summary>Gets a file or directory.</summary>
    /// <param name="path">The path of the entry.</param>
    /// <returns>The entry.</returns>
    /// <exception cref="EntryNotFoundException">Nothing exists at the path.</exception>
    VirtualEntry GetEntry(DiskPath path);

    /// <summary>Gets a file.</summary>
    /// <param name="path">The path of the file.</param>
    /// <returns>The file.</returns>
    /// <exception cref="EntryNotFoundException">There is no file at the path.</exception>
    FileEntry GetFile(DiskPath path);

    /// <summary>Gets a directory.</summary>
    /// <param name="path">The path of the directory.</param>
    /// <returns>The directory.</returns>
    /// <exception cref="EntryNotFoundException">There is no directory at the path.</exception>
    DirectoryEntry GetDirectory(DiskPath path);

    /// <summary>Lists the contents of a directory: first the directories, then the files, each sorted by name.</summary>
    /// <param name="directory">The directory to list.</param>
    /// <param name="includeHidden">Whether hidden entries are included.</param>
    /// <returns>The contents of the directory.</returns>
    /// <exception cref="EntryNotFoundException">There is no directory at the path.</exception>
    IReadOnlyList<VirtualEntry> List(DiskPath directory, bool includeHidden = false);

    /// <summary>Calculates the totals for the contents of a directory.</summary>
    /// <param name="directory">The directory to measure.</param>
    /// <param name="recursive">Whether the contents of subdirectories are included.</param>
    /// <param name="includeHidden">Whether hidden entries are included.</param>
    /// <returns>The totals.</returns>
    /// <exception cref="EntryNotFoundException">There is no directory at the path.</exception>
    DirectoryStatistics GetStatistics(DiskPath directory, bool recursive = true, bool includeHidden = true);

    /// <summary>Creates a directory and any missing parent. If the directory already exists, it is returned as it is.</summary>
    /// <param name="path">The path of the directory.</param>
    /// <returns>The directory.</returns>
    /// <exception cref="EntryAlreadyExistsException">A file exists at the path, or at one of its parents.</exception>
    DirectoryEntry CreateDirectory(DiskPath path);

    /// <summary>Opens a file for reading.</summary>
    /// <param name="path">The path of the file.</param>
    /// <returns>
    /// A read-only stream that can seek. It keeps showing the contents from when it was opened, even if the file is changed or deleted.
    /// Dispose of it before the disk.
    /// </returns>
    /// <exception cref="EntryNotFoundException">There is no file at the path.</exception>
    /// <exception cref="DiskCorruptedException">Reading from the stream throws this if the contents are damaged.</exception>
    Stream OpenRead(DiskPath path);

    /// <summary>Creates a file, or replaces its contents, with everything left in a stream. Missing directories are created.</summary>
    /// <param name="path">The path of the file.</param>
    /// <param name="content">The stream to read the contents from. It is not closed.</param>
    /// <param name="overwrite">Whether an existing file is replaced. Its attributes and creation date are kept.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The file.</returns>
    /// <exception cref="EntryAlreadyExistsException">
    /// The file exists and <paramref name="overwrite"/> is <see langword="false"/>, or a directory exists at the path.
    /// </exception>
    /// <exception cref="ReadOnlyEntryException">The existing file is read-only.</exception>
    /// <exception cref="DiskFullException">The contents do not fit in the disk.</exception>
    FileEntry WriteFile(DiskPath path, Stream content, bool overwrite = false, CancellationToken cancellationToken = default);

    /// <summary>Permanently deletes a file or directory. See also <see cref="IRecycleBin.Recycle"/>.</summary>
    /// <param name="path">The path of the entry.</param>
    /// <param name="recursive">Whether a directory that is not empty is deleted together with its contents.</param>
    /// <param name="force">Whether read-only entries are deleted too.</param>
    /// <exception cref="EntryNotFoundException">Nothing exists at the path.</exception>
    /// <exception cref="ReadOnlyEntryException">
    /// The entry, or something inside it, is read-only and <paramref name="force"/> is <see langword="false"/>. Nothing is deleted.
    /// </exception>
    /// <exception cref="InvalidDiskOperationException">
    /// The path is the root, or the directory is not empty and <paramref name="recursive"/> is <see langword="false"/>.
    /// </exception>
    void Delete(DiskPath path, bool recursive = false, bool force = false);

    /// <summary>Changes the name of a file or directory.</summary>
    /// <param name="path">The current path.</param>
    /// <param name="newName">The new name, without directories.</param>
    /// <returns>The renamed entry.</returns>
    /// <exception cref="EntryNotFoundException">Nothing exists at the path.</exception>
    /// <exception cref="EntryAlreadyExistsException">The new name is already in use.</exception>
    /// <exception cref="InvalidEntryPathException">The new name is not valid.</exception>
    VirtualEntry Rename(DiskPath path, string newName);

    /// <summary>
    /// Copies a file or directory. This is immediate and takes no extra space for contents, because the copies share the same storage
    /// until one of them changes.
    /// </summary>
    /// <param name="source">The path to copy.</param>
    /// <param name="destination">The path of the copy, including its name. Its directory must exist.</param>
    /// <param name="overwrite">Whether existing files are replaced and existing directories merged.</param>
    /// <returns>The copy.</returns>
    /// <exception cref="EntryNotFoundException">The source or the directory of the destination does not exist.</exception>
    /// <exception cref="EntryAlreadyExistsException">The destination exists and cannot be replaced.</exception>
    /// <exception cref="ReadOnlyEntryException">A file that would be replaced is read-only.</exception>
    /// <exception cref="InvalidDiskOperationException">One of the paths contains the other.</exception>
    VirtualEntry Copy(DiskPath source, DiskPath destination, bool overwrite = false);

    /// <summary>Moves a file or directory.</summary>
    /// <param name="source">The path to move.</param>
    /// <param name="destination">The new path, including the name. Its directory must exist.</param>
    /// <param name="overwrite">Whether existing files are replaced and existing directories merged.</param>
    /// <returns>The entry in its new place.</returns>
    /// <exception cref="EntryNotFoundException">The source or the directory of the destination does not exist.</exception>
    /// <exception cref="EntryAlreadyExistsException">The destination exists and cannot be replaced.</exception>
    /// <exception cref="ReadOnlyEntryException">A file that would be replaced is read-only.</exception>
    /// <exception cref="InvalidDiskOperationException">One of the paths contains the other.</exception>
    VirtualEntry Move(DiskPath source, DiskPath destination, bool overwrite = false);

    /// <summary>Replaces the attributes of a file or directory.</summary>
    /// <param name="path">The path of the entry.</param>
    /// <param name="attributes">The new attributes.</param>
    /// <returns>The changed entry.</returns>
    /// <exception cref="EntryNotFoundException">Nothing exists at the path.</exception>
    /// <exception cref="InvalidDiskOperationException">The path is the root.</exception>
    VirtualEntry SetAttributes(DiskPath path, EntryAttributes attributes);

    /// <summary>Changes the dates of a file or directory.</summary>
    /// <param name="path">The path of the entry.</param>
    /// <param name="createdOn">The new creation date, or <see langword="null"/> to keep the current one.</param>
    /// <param name="modifiedOn">The new modification date, or <see langword="null"/> to keep the current one.</param>
    /// <returns>The changed entry.</returns>
    /// <exception cref="EntryNotFoundException">Nothing exists at the path.</exception>
    VirtualEntry SetDates(DiskPath path, DateTimeOffset? createdOn = null, DateTimeOffset? modifiedOn = null);
}
