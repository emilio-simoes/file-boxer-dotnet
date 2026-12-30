using FileBoxer.FileSystem;
using FileBoxer.Storage;

namespace FileBoxer.Maintenance;

/// <inheritdoc/>
internal sealed class DiskMaintenance(DiskSession session) : IDiskMaintenance {
    public void Defragment(IProgress<OperationProgress>? progress = null, CancellationToken cancellationToken = default) {
        session.Defragment((completed, total) => progress?.Report(new OperationProgress(session.File.Path, 0, 1, completed, total)),
            cancellationToken);
    }

    public void Format() {
        session.Format();
    }

    public VerificationResult Verify(IProgress<OperationProgress>? progress = null, CancellationToken cancellationToken = default) {
        return session.Read(() => {
            List<(DiskPath Path, FileNode File)> files = [.. GetFiles()];
            ProgressTracker tracker = new(progress, files.Count, files.Sum(item => item.File.Length));
            Dictionary<Blob, bool> results = [];
            List<DiskPath> damaged = [];
            byte[] buffer = new byte[BlockFormat.BlockSize];
            foreach ((DiskPath path, FileNode file) in files) {
                tracker.Start(path.Value);
                if (file.Content is { } blob) {
                    if (!results.TryGetValue(blob, out bool isHealthy)) {
                        isHealthy = IsHealthy(blob, buffer, cancellationToken);
                        results.Add(blob, isHealthy);
                    }

                    if (!isHealthy) {
                        damaged.Add(path);
                    }

                    for (long remaining = blob.Length; remaining > 0; remaining -= int.MaxValue) {
                        tracker.Advance((int)Math.Min(remaining, int.MaxValue));
                    }
                }

                tracker.Complete();
            }

            return new VerificationResult(files.Count, damaged);
        });
    }

    public void Backup(string destination, bool overwrite = false, IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default) {
        session.Read(() => {
            DiskBackup.Write(session.File, destination, overwrite, progress, cancellationToken);
            return true;
        });
    }

    private bool IsHealthy(Blob blob, byte[] buffer, CancellationToken cancellationToken) {
        try {
            using Stream stream = session.OpenRead(blob);
            while (stream.Read(buffer) > 0) {
                cancellationToken.ThrowIfCancellationRequested();
            }

            return true;
        } catch (DiskCorruptedException) {
            return false;
        }
    }

    private IEnumerable<(DiskPath Path, FileNode File)> GetFiles() {
        foreach (FileNode file in session.State.Root.SelfAndDescendants().OfType<FileNode>()) {
            yield return (file.GetPath(), file);
        }

        foreach (RecycledNode item in session.State.RecycleBin) {
            foreach (FileNode file in item.Node.SelfAndDescendants().OfType<FileNode>()) {
                yield return (file == item.Node ? item.OriginalPath : item.OriginalPath.Combine(file.GetPath().Value), file);
            }
        }
    }
}
