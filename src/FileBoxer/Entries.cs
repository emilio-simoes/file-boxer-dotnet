namespace FileBoxer;

/// <summary>An immutable snapshot of a file or directory in a virtual disk.</summary>
/// <remarks>Snapshots are not updated when the disk changes. Ask the disk for the entry again to see its current state.</remarks>
public abstract record VirtualEntry {
    private protected VirtualEntry() { }

    /// <summary>Gets the full path of the entry.</summary>
    public required DiskPath Path { get; init; }

    /// <summary>Gets the name of the entry, or an empty string for the root directory.</summary>
    public string Name => Path.Name;

    /// <summary>Gets whether the entry is a file or a directory.</summary>
    public abstract EntryKind Kind { get; }

    /// <summary>Gets the attributes of the entry.</summary>
    public required EntryAttributes Attributes { get; init; }

    /// <summary>Gets the name of the owner of the entry.</summary>
    public required string Owner { get; init; }

    /// <summary>Gets when the entry was created.</summary>
    public required DateTimeOffset CreatedOn { get; init; }

    /// <summary>Gets when the entry was last modified.</summary>
    public required DateTimeOffset ModifiedOn { get; init; }

    /// <summary>
    /// Gets when the contents of the entry were last read or written. Reads are only saved to the disk file together with the next change.
    /// </summary>
    public required DateTimeOffset AccessedOn { get; init; }

    /// <summary>Gets a value indicating whether the entry is hidden.</summary>
    public bool IsHidden => (Attributes & EntryAttributes.Hidden) != 0;

    /// <summary>Gets a value indicating whether the entry is read-only.</summary>
    public bool IsReadOnly => (Attributes & EntryAttributes.ReadOnly) != 0;
}

/// <summary>An immutable snapshot of a file in a virtual disk.</summary>
public sealed record FileEntry : VirtualEntry {
    internal FileEntry() { }

    /// <inheritdoc/>
    public override EntryKind Kind => EntryKind.File;

    /// <summary>Gets the length of the file, in bytes.</summary>
    public required long Length { get; init; }

    /// <summary>
    /// Gets the space the file takes in the virtual disk, in bytes, after compression and rounded up to whole clusters.
    /// </summary>
    public required long SizeOnDisk { get; init; }

    /// <summary>Gets a value indicating whether the contents are stored compressed.</summary>
    public required bool IsCompressed { get; init; }

    /// <summary>Gets a value indicating whether the contents are stored encrypted.</summary>
    public required bool IsEncrypted { get; init; }
}

/// <summary>An immutable snapshot of a directory in a virtual disk.</summary>
public sealed record DirectoryEntry : VirtualEntry {
    internal DirectoryEntry() { }

    /// <inheritdoc/>
    public override EntryKind Kind => EntryKind.Directory;

    /// <summary>Gets the number of files directly inside the directory, including hidden ones.</summary>
    public required int FileCount { get; init; }

    /// <summary>Gets the number of directories directly inside the directory, including hidden ones.</summary>
    public required int DirectoryCount { get; init; }

    /// <summary>Gets a value indicating whether the directory has no contents.</summary>
    public bool IsEmpty => FileCount == 0 && DirectoryCount == 0;
}

/// <summary>The totals for the contents of a directory.</summary>
/// <param name="Files">The number of files.</param>
/// <param name="Directories">The number of directories, not counting the directory itself.</param>
/// <param name="Length">The total length of the files, in bytes.</param>
/// <param name="SizeOnDisk">
/// The total space the files take in the virtual disk, in bytes. Copies that share the same storage are counted once.
/// </param>
public sealed record DirectoryStatistics(int Files, int Directories, long Length, long SizeOnDisk);
