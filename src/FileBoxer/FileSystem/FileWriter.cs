using FileBoxer.Storage;

namespace FileBoxer.FileSystem;

/// <summary>Stores the contents of files. Shared by direct writes and imports.</summary>
internal static class FileWriter {
    public static FileNode Write(DiskSession session, FileTree tree, DiskPath path, Stream content, bool overwrite,
        Action<int>? onProgress, CancellationToken cancellationToken) {
        FileNode? existing = null;
        switch (tree.Find(path)) {
            case FileNode file when overwrite:
                existing = file.IsReadOnly ? throw new ReadOnlyEntryException(path) : file;
                break;
            case not null:
                throw new EntryAlreadyExistsException(path);
        }

        // The contents are stored first, so a failure here leaves the tree untouched.
        Blob? blob = session.Blobs.Write(content, session.Allocator, session.State.MaximumLength, onProgress, cancellationToken);
        if (existing is not null) {
            existing.Content = blob;
            existing.ModifiedOn = session.Now;
            existing.AccessedOn = existing.ModifiedOn;
            session.Report(DiskChange.Modified, path);
            return existing;
        }

        FileNode node = tree.Initialize(new FileNode { Name = path.Name, Content = blob });
        tree.Attach(tree.EnsureDirectory(path.Parent), node);
        session.Report(DiskChange.Created, path);
        return node;
    }
}
