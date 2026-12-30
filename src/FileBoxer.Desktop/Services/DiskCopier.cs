namespace FileBoxer.Desktop.Services;

/// <summary>Copies entries from one disk to another. Nothing is written outside the disks, so encrypted contents stay protected.</summary>
internal static class DiskCopier {
    public static void Copy(VirtualDisk source, IReadOnlyList<DiskPath> paths, VirtualDisk target, DiskPath directory, bool overwrite,
        IProgress<OperationProgress> progress, CancellationToken cancellationToken) {
        long total = paths.Sum(path => source.Files.GetEntry(path) is FileEntry file ? file.Length : source.Files.GetStatistics(path).Length);
        long completed = 0;
        int files = 0;
        using DiskTransaction transaction = target.BeginTransaction();
        foreach (DiskPath path in paths) {
            CopyEntry(source.Files.GetEntry(path), directory.Combine(path.Name));
        }

        transaction.Commit();
        return;

        void CopyEntry(VirtualEntry entry, DiskPath destination) {
            cancellationToken.ThrowIfCancellationRequested();
            if (entry is FileEntry file) {
                progress.Report(new OperationProgress(entry.Path.Value, files, files + 1, completed, total));
                using Stream content = source.Files.OpenRead(entry.Path);
                target.Files.WriteFile(destination, content, overwrite, cancellationToken);
                completed += file.Length;
                files++;
            } else {
                if (!overwrite && target.Files.Exists(destination)) {
                    throw new EntryAlreadyExistsException(destination);
                }

                target.Files.CreateDirectory(destination);
                foreach (VirtualEntry child in source.Files.List(entry.Path, true)) {
                    CopyEntry(child, destination.Combine(child.Name));
                }
            }

            target.Files.SetDates(destination, entry.CreatedOn, entry.ModifiedOn);
            target.Files.SetAttributes(destination, entry.Attributes);
        }
    }
}
