namespace FileBoxer;

/// <summary>Information about a virtual disk.</summary>
public sealed record VirtualDiskInfo {
    internal VirtualDiskInfo() { }

    /// <summary>Gets the unique identifier of the disk, generated when it was created.</summary>
    public required Guid Id { get; init; }

    /// <summary>Gets the label of the disk.</summary>
    public required string Label { get; init; }

    /// <summary>Gets the owner of the disk, which is also the owner of new files and directories.</summary>
    public required string Owner { get; init; }

    /// <summary>Gets the full path of the disk file in the host file system.</summary>
    public required string Location { get; init; }

    /// <summary>Gets when the disk was created.</summary>
    public required DateTimeOffset CreatedOn { get; init; }

    /// <summary>Gets the version of the disk format.</summary>
    public required int Version { get; init; }

    /// <summary>Gets the cluster size.</summary>
    public required ClusterSize ClusterSize { get; init; }

    /// <summary>Gets the algorithm that compresses the contents.</summary>
    public required CompressionType Compression { get; init; }

    /// <summary>Gets the algorithm that encrypts the contents.</summary>
    public required EncryptionType Encryption { get; init; }

    /// <summary>Gets a value indicating whether the contents are compressed.</summary>
    public bool IsCompressed => Compression != CompressionType.None;

    /// <summary>Gets a value indicating whether the contents are encrypted.</summary>
    public bool IsEncrypted => Encryption != EncryptionType.None;

    /// <summary>Gets the current length of the disk file, in bytes.</summary>
    public required long Length { get; init; }

    /// <summary>Gets the maximum length of the disk file, in bytes.</summary>
    public required long MaximumLength { get; init; }

    /// <summary>Gets the space in use, in bytes, including the space the disk needs for itself.</summary>
    public required long UsedSpace { get; init; }

    /// <summary>Gets the space still available, in bytes, before <see cref="MaximumLength"/> is reached.</summary>
    public long FreeSpace => Math.Max(0, MaximumLength - UsedSpace);

    /// <summary>
    /// Gets the share of files that are not stored in one piece, from 0 to 1. See <see cref="Maintenance.IDiskMaintenance.Defragment"/>.
    /// </summary>
    public required double Fragmentation { get; init; }
}

/// <summary>The information that can be read from a virtual disk file without opening it, even if it is encrypted.</summary>
/// <param name="Id">The unique identifier of the disk.</param>
/// <param name="CreatedOn">When the disk was created.</param>
/// <param name="ClusterSize">The cluster size.</param>
/// <param name="Compression">The algorithm that compresses the contents.</param>
/// <param name="Encryption">The algorithm that encrypts the contents.</param>
public sealed record VirtualDiskHeader(
    Guid Id,
    DateTimeOffset CreatedOn,
    ClusterSize ClusterSize,
    CompressionType Compression,
    EncryptionType Encryption) {
    /// <summary>Gets a value indicating whether a password is needed to open the disk.</summary>
    public bool IsEncrypted => Encryption != EncryptionType.None;
}
