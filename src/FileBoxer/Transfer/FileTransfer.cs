using FileBoxer.FileSystem;
using FileBoxer.Storage;

namespace FileBoxer.Transfer;

/// <inheritdoc/>
internal sealed class FileTransfer(DiskSession session, FileTree tree) : IFileTransfer {
    private const int BufferSize = 128 * 1024;

    public IReadOnlyList<VirtualEntry> Import(IEnumerable<string> sources, DiskPath destination, TransferOptions? options = null,
        IProgress<OperationProgress>? progress = null, CancellationToken cancellationToken = default) {
        ArgumentNullException.ThrowIfNull(sources);
        options ??= TransferOptions.Default;

        List<ImportItem> items = [];
        List<DiskPath> roots = [];
        foreach (string source in sources) {
            FileSystemInfo info = GetHostEntry(source);
            // Importing "/" or "C:\" has no name to use, so its contents go directly to the destination.
            DiskPath target = info is DirectoryInfo { Parent: null } ? destination : destination.Append(DiskPath.NormalizeName(info.Name));
            roots.Add(target);
            // The name comes from the link, but everything else from the file it points to.
            FileSystemInfo content = info is FileInfo { LinkTarget: not null } ? ResolveFile(info)! : info;
            CollectHostEntries(content, target, options, items, cancellationToken);
        }

        ProgressTracker tracker = new(progress, items.Count(item => item.Source is FileInfo),
            items.Sum(item => (item.Source as FileInfo)?.Length ?? 0));

        return session.Change(() => {
            tree.EnsureDirectory(destination);
            foreach (ImportItem item in items) {
                cancellationToken.ThrowIfCancellationRequested();
                if (item.Source is FileInfo file) {
                    ImportFile(file, item.Target, options, tracker, cancellationToken);
                } else {
                    item.IsNew = tree.Find(item.Target) is null;
                    tree.EnsureDirectory(item.Target);
                }
            }

            if (options.PreserveDates) {
                // Adding files changes the date of their directory, so directories are done at the end.
                foreach (ImportItem item in items.Where(item => item is { Source: DirectoryInfo, IsNew: true })) {
                    CopyDates(item.Source, tree.Get(item.Target));
                }
            }

            return roots.Select(root => tree.ToEntry(tree.Get(root), root)).ToList();
        });
    }

    public IReadOnlyList<string> Export(IEnumerable<DiskPath> sources, string destination, TransferOptions? options = null,
        IProgress<OperationProgress>? progress = null, CancellationToken cancellationToken = default) {
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentException.ThrowIfNullOrEmpty(destination);
        options ??= TransferOptions.Default;
        destination = Path.GetFullPath(destination);

        return session.Read(() => {
            List<ExportItem> items = [];
            List<string> roots = [];
            foreach (DiskPath source in sources) {
                Node node = tree.Get(source);
                IEnumerable<Node> selected = source.IsRoot ?
                    ((DirectoryNode)node).Children.Where(child => options.IncludeHidden || !child.IsHidden) :
                    [node];

                foreach (Node child in selected) {
                    string target = Path.Combine(destination, HostFileName.FromEntryName(child.Name));
                    roots.Add(target);
                    CollectNodes(child, target, options, items);
                }
            }

            ProgressTracker tracker = new(progress, items.Count(item => item.Node is FileNode),
                items.Sum(item => (item.Node as FileNode)?.Length ?? 0));

            Directory.CreateDirectory(destination);
            foreach (ExportItem item in items) {
                cancellationToken.ThrowIfCancellationRequested();
                if (item.Node is FileNode file) {
                    ExportFile(file, item.Target, options, tracker, cancellationToken);
                } else {
                    item.IsNew = !Directory.Exists(item.Target);
                    Directory.CreateDirectory(item.Target);
                }
            }

            if (options.PreserveDates) {
                foreach (ExportItem item in items.Where(item => item is { Node: DirectoryNode, IsNew: true }).Reverse()) {
                    CopyDates(item.Node, new DirectoryInfo(item.Target));
                }
            }

            return roots;
        });
    }

    private static FileSystemInfo GetHostEntry(string source) {
        ArgumentException.ThrowIfNullOrEmpty(source);
        source = Path.TrimEndingDirectorySeparator(Path.GetFullPath(source));
        if (Directory.Exists(source)) {
            return new DirectoryInfo(source);
        }

        FileInfo file = new(source);
        return file.Exists && (file.LinkTarget is null || ResolveFile(file) is not null) ? file : throw new FileNotFoundException($"'{source}' does not exist.", source);
    }

    private static void CollectHostEntries(FileSystemInfo source, DiskPath target, TransferOptions options, List<ImportItem> items,
        CancellationToken cancellationToken) {
        cancellationToken.ThrowIfCancellationRequested();
        items.Add(new ImportItem(source, target));
        if (source is not DirectoryInfo directory) {
            return;
        }

        foreach (FileSystemInfo child in directory.EnumerateFileSystemInfos()) {
            if (!options.IncludeHidden && (child.Attributes & FileAttributes.Hidden) != 0) {
                continue;
            }

            // A link to a directory can point to one of its parents, which would never end, and a broken link has no contents.
            FileSystemInfo? content = child.LinkTarget is null ? child : ResolveFile(child);
            if (content is not null) {
                CollectHostEntries(content, target.Append(DiskPath.NormalizeName(child.Name)), options, items, cancellationToken);
            }
        }
    }

    /// <summary>Gets the file that a link points to, or null if it points to something else or to nothing.</summary>
    private static FileInfo? ResolveFile(FileSystemInfo link) {
        try {
            return link.ResolveLinkTarget(true) is FileInfo { Exists: true } file && !Directory.Exists(file.FullName) ? file : null;
        } catch (IOException) {
            // The links form a circle.
            return null;
        }
    }

    private void ImportFile(FileInfo source, DiskPath target, TransferOptions options, ProgressTracker tracker,
        CancellationToken cancellationToken) {
        tracker.Start(source.FullName);
        using FileStream stream = new(source.FullName, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.SequentialScan);
        FileNode node = FileWriter.Write(session, tree, target, stream, options.Overwrite, tracker.Advance, cancellationToken);
        if (options.PreserveDates) {
            CopyDates(source, node);
        }

        tracker.Complete();
    }

    private void ExportFile(FileNode node, string target, TransferOptions options, ProgressTracker tracker,
        CancellationToken cancellationToken) {
        tracker.Start(node.GetPath().Value);
        if (!options.Overwrite && File.Exists(target)) {
            throw new HostFileExistsException(target);
        }

        string temporary = TemporaryFile.GetPathFor(target);
        try {
            using (FileStream output = new(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1)) {
                if (node.Content is not null) {
                    using Stream input = session.OpenRead(node.Content);
                    byte[] buffer = new byte[BufferSize];
                    int count;
                    while ((count = input.Read(buffer)) > 0) {
                        cancellationToken.ThrowIfCancellationRequested();
                        output.Write(buffer, 0, count);
                        tracker.Advance(count);
                    }
                }
            }

            FileInfo file = new(temporary);
            if (options.PreserveDates) {
                CopyDates(node, file);
            }

            File.Move(temporary, target, options.Overwrite);
        } catch {
            TemporaryFile.TryDelete(temporary);
            throw;
        }

        node.AccessedOn = session.Now;
        tracker.Complete();
    }

    private static void CollectNodes(Node node, string target, TransferOptions options, List<ExportItem> items) {
        items.Add(new ExportItem(node, target));
        if (node is DirectoryNode directory) {
            foreach (Node child in directory.Children.Where(child => options.IncludeHidden || !child.IsHidden)) {
                CollectNodes(child, Path.Combine(target, HostFileName.FromEntryName(child.Name)), options, items);
            }
        }
    }

    private static void CopyDates(FileSystemInfo source, Node target) {
        target.CreatedOn = new DateTimeOffset(source.CreationTimeUtc, TimeSpan.Zero);
        target.ModifiedOn = new DateTimeOffset(source.LastWriteTimeUtc, TimeSpan.Zero);
    }

    private static void CopyDates(Node source, FileSystemInfo target) {
        // Some systems cannot store the creation date and change the modification date instead, so the order matters.
        target.CreationTimeUtc = source.CreatedOn.UtcDateTime;
        target.LastWriteTimeUtc = source.ModifiedOn.UtcDateTime;
    }

    private sealed record ImportItem(FileSystemInfo Source, DiskPath Target) {
        public bool IsNew { get; set; }
    }

    private sealed record ExportItem(Node Node, string Target) {
        public bool IsNew { get; set; }
    }
}
