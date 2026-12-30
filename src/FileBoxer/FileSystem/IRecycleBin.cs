namespace FileBoxer.FileSystem;

/// <summary>Keeps deleted files and directories until they are restored or permanently deleted. They still take space in the disk.</summary>
public interface IRecycleBin {
    /// <summary>Lists the contents of the recycle bin, the most recent first.</summary>
    /// <returns>The recycled entries.</returns>
    IReadOnlyList<RecycledEntry> List();

    /// <summary>Moves a file or directory to the recycle bin.</summary>
    /// <param name="path">The path of the entry.</param>
    /// <param name="force">Whether read-only entries are recycled too.</param>
    /// <returns>The recycled entry.</returns>
    /// <exception cref="EntryNotFoundException">Nothing exists at the path.</exception>
    /// <exception cref="ReadOnlyEntryException">
    /// The entry, or something inside it, is read-only and <paramref name="force"/> is <see langword="false"/>.
    /// </exception>
    /// <exception cref="InvalidDiskOperationException">The path is the root.</exception>
    RecycledEntry Recycle(DiskPath path, bool force = false);

    /// <summary>Restores an entry, creating its directory again if it no longer exists.</summary>
    /// <param name="id">The identifier of the recycled entry.</param>
    /// <param name="destination">
    /// The path to restore to, including the name, or <see langword="null"/> for the original path.
    /// </param>
    /// <returns>The restored entry.</returns>
    /// <exception cref="EntryNotFoundException">There is no recycled entry with that identifier.</exception>
    /// <exception cref="EntryAlreadyExistsException">The destination is already in use. The entry stays in the recycle bin.</exception>
    VirtualEntry Restore(Guid id, DiskPath? destination = null);

    /// <summary>Permanently deletes one recycled entry.</summary>
    /// <param name="id">The identifier of the recycled entry.</param>
    /// <exception cref="EntryNotFoundException">There is no recycled entry with that identifier.</exception>
    void Delete(Guid id);

    /// <summary>Permanently deletes everything in the recycle bin.</summary>
    /// <returns>The number of entries deleted.</returns>
    int Empty();
}

/// <summary>A file or directory in the recycle bin.</summary>
/// <param name="Id">The identifier of the recycled entry.</param>
/// <param name="Entry">The entry as it was when it was deleted, with its original path.</param>
/// <param name="RecycledOn">When the entry was deleted.</param>
/// <param name="Length">The length of the file, or the total length of the files in the directory, in bytes.</param>
public sealed record RecycledEntry(Guid Id, VirtualEntry Entry, DateTimeOffset RecycledOn, long Length) {
    /// <summary>Gets the path the entry had before it was deleted.</summary>
    public DiskPath OriginalPath => Entry.Path;
}
