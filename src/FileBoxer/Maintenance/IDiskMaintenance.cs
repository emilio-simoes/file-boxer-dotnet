namespace FileBoxer.Maintenance;

/// <summary>Keeps a virtual disk healthy.</summary>
public interface IDiskMaintenance {
    /// <summary>
    /// Stores every file in one piece and removes the unused space. The disk file is only replaced when the new one is complete, so
    /// the host needs enough free space for a copy. Files are never decrypted in the process.
    /// </summary>
    /// <param name="progress">Receives the progress of the operation.</param>
    /// <param name="cancellationToken">Cancels the operation, leaving the disk as it was.</param>
    /// <exception cref="InvalidDiskOperationException">A transaction is in progress, or a file is being read.</exception>
    void Defragment(IProgress<OperationProgress>? progress = null, CancellationToken cancellationToken = default);

    /// <summary>Permanently deletes everything in the disk, including the recycle bin. The label, owner and password are kept.</summary>
    void Format();

    /// <summary>Reads every file, including the ones in the recycle bin, to check that nothing is damaged.</summary>
    /// <param name="progress">Receives the progress of the operation.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The result of the verification.</returns>
    VerificationResult Verify(IProgress<OperationProgress>? progress = null, CancellationToken cancellationToken = default);

    /// <summary>Saves a compressed copy of the whole disk. A backup of an encrypted disk needs the same password.</summary>
    /// <param name="destination">The path of the backup file. By convention, its extension is <c>.fbak</c>.</param>
    /// <param name="overwrite">Whether an existing file is replaced.</param>
    /// <param name="progress">Receives the progress of the operation.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <exception cref="HostFileExistsException">The file exists and <paramref name="overwrite"/> is <see langword="false"/>.</exception>
    /// <seealso cref="DiskBackup.Restore"/>
    void Backup(string destination, bool overwrite = false, IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default);
}

/// <summary>The result of verifying a virtual disk.</summary>
/// <param name="CheckedFiles">The number of files that were checked.</param>
/// <param name="DamagedFiles">The paths of the files with damaged contents. For recycled files, this is the original path.</param>
public sealed record VerificationResult(int CheckedFiles, IReadOnlyList<DiskPath> DamagedFiles) {
    /// <summary>Gets a value indicating whether no damage was found.</summary>
    public bool IsHealthy => DamagedFiles.Count == 0;
}
