namespace FileBoxer.Transfer;

/// <summary>Copies files and directories between the host computer and a virtual disk.</summary>
public interface IFileTransfer {
    /// <summary>Adds files and directories from the host to the virtual disk. If something fails, nothing is added.</summary>
    /// <param name="sources">The host paths of the files and directories. Links to directories inside them are skipped.</param>
    /// <param name="destination">The directory of the virtual disk that receives them. It is created if it does not exist.</param>
    /// <param name="options">The options, or <see langword="null"/> for the default ones.</param>
    /// <param name="progress">Receives the progress of the operation.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The entries added directly to the destination, one for each source.</returns>
    /// <exception cref="FileNotFoundException">A source does not exist.</exception>
    /// <exception cref="EntryAlreadyExistsException">A file already exists and <see cref="TransferOptions.Overwrite"/> is not set.</exception>
    /// <exception cref="ReadOnlyEntryException">A file that would be replaced is read-only.</exception>
    /// <exception cref="DiskFullException">The files do not fit in the disk.</exception>
    IReadOnlyList<VirtualEntry> Import(IEnumerable<string> sources, DiskPath destination, TransferOptions? options = null,
        IProgress<OperationProgress>? progress = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Extracts files and directories from the virtual disk to the host. Each file only gets its final name when it is complete.
    /// Files extracted before an error are kept.
    /// </summary>
    /// <param name="sources">The paths in the virtual disk. The root directory extracts all the contents of the disk.</param>
    /// <param name="destination">The host directory that receives them. It is created if it does not exist.</param>
    /// <param name="options">The options, or <see langword="null"/> for the default ones.</param>
    /// <param name="progress">Receives the progress of the operation.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The host paths created directly in the destination.</returns>
    /// <exception cref="EntryNotFoundException">A source does not exist.</exception>
    /// <exception cref="HostFileExistsException">A host file already exists and <see cref="TransferOptions.Overwrite"/> is not set.</exception>
    /// <exception cref="DiskCorruptedException">The contents of a file are damaged.</exception>
    IReadOnlyList<string> Export(IEnumerable<DiskPath> sources, string destination, TransferOptions? options = null,
        IProgress<OperationProgress>? progress = null, CancellationToken cancellationToken = default);
}

/// <summary>The options for importing and exporting.</summary>
public sealed record TransferOptions {
    /// <summary>Gets a value indicating whether existing files are replaced. Existing directories are always merged.</summary>
    public bool Overwrite { get; init; }

    /// <summary>Gets a value indicating whether creation and modification dates are preserved. The default is <see langword="true"/>.</summary>
    public bool PreserveDates { get; init; } = true;

    /// <summary>
    /// Gets a value indicating whether hidden entries inside directories are included. The default is <see langword="true"/>.
    /// </summary>
    public bool IncludeHidden { get; init; } = true;

    internal static TransferOptions Default { get; } = new();
}
