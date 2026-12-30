using FileBoxer.Storage;

namespace FileBoxer.FileSystem;

/// <summary>The rules for finding and changing nodes, shared by every service.</summary>
internal sealed class FileTree(DiskSession session) {
    public Node? Find(DiskPath path) {
        Node? node = session.State.Root;
        foreach (string name in path.Segments) {
            node = (node as DirectoryNode)?.Find(name);
            if (node is null) {
                return null;
            }
        }

        return node;
    }

    public Node Get(DiskPath path) {
        return Find(path) ?? throw new EntryNotFoundException(path);
    }

    public DirectoryNode GetDirectory(DiskPath path) {
        return Get(path) as DirectoryNode ?? throw new EntryNotFoundException(path, $"'{path}' is not a directory.");
    }

    public FileNode GetFile(DiskPath path) {
        return Get(path) as FileNode ?? throw new EntryNotFoundException(path, $"'{path}' is not a file.");
    }

    /// <summary>Gets a directory, creating it and its parents if they do not exist.</summary>
    public DirectoryNode EnsureDirectory(DiskPath path) {
        if (path.IsRoot) {
            return session.State.Root;
        }

        switch (Find(path)) {
            case DirectoryNode existing:
                return existing;
            case not null:
                throw new EntryAlreadyExistsException(path);
        }

        DirectoryNode parent = EnsureDirectory(path.Parent);
        DirectoryNode directory = Initialize(new DirectoryNode { Name = path.Name });
        Attach(parent, directory);
        session.Report(DiskChange.Created, path);
        return directory;
    }

    public T Initialize<T>(T node) where T : Node {
        DateTimeOffset now = session.Now;
        node.Owner = session.State.Owner;
        node.CreatedOn = now;
        node.ModifiedOn = now;
        node.AccessedOn = now;
        return node;
    }

    public void Attach(DirectoryNode parent, Node node) {
        int depth = parent.GetPath().Segments.Count + GetHeight(node);
        if (depth > DiskPath.MaximumDepth) {
            throw new InvalidDiskOperationException($"Directories cannot be nested more than {DiskPath.MaximumDepth} levels deep.");
        }

        if (!parent.TryAdd(node)) {
            throw new EntryAlreadyExistsException(parent.GetPath().Append(node.Name));
        }

        parent.ModifiedOn = session.Now;
    }

    public void Detach(Node node) {
        DirectoryNode parent = node.Parent ?? throw new InvalidDiskOperationException("The root directory cannot be changed this way.");
        parent.Remove(node);
        parent.ModifiedOn = session.Now;
    }

    /// <summary>Fails if a node, or anything inside it, is read-only.</summary>
    public static void EnsureNotReadOnly(Node node) {
        Node? readOnly = node.SelfAndDescendants().FirstOrDefault(item => item.IsReadOnly);
        if (readOnly is not null) {
            throw new ReadOnlyEntryException(readOnly.GetPath());
        }
    }

    public VirtualEntry ToEntry(Node node) {
        return ToEntry(node, node.GetPath());
    }

    public VirtualEntry ToEntry(Node node, DiskPath path) {
        return node switch {
            FileNode file => new FileEntry {
                Path = path,
                Attributes = file.Attributes,
                Owner = file.Owner,
                CreatedOn = file.CreatedOn,
                ModifiedOn = file.ModifiedOn,
                AccessedOn = file.AccessedOn,
                Length = file.Length,
                SizeOnDisk = GetSizeOnDisk(file.Content),
                IsCompressed = file.Content?.IsCompressed ?? false,
                IsEncrypted = session.Header.Encryption != EncryptionType.None
            },
            DirectoryNode directory => new DirectoryEntry {
                Path = path,
                Attributes = directory.Attributes,
                Owner = directory.Owner,
                CreatedOn = directory.CreatedOn,
                ModifiedOn = directory.ModifiedOn,
                AccessedOn = directory.AccessedOn,
                FileCount = directory.Children.Count(child => child is FileNode),
                DirectoryCount = directory.Children.Count(child => child is DirectoryNode)
            },
            _ => throw new InvalidOperationException("Unknown node type.")
        };
    }

    public DirectoryStatistics GetStatistics(DirectoryNode directory, bool recursive, bool includeHidden) {
        int files = 0;
        int directories = 0;
        long length = 0;
        HashSet<Blob> blobs = [];
        Stack<DirectoryNode> pending = new([directory]);
        while (pending.TryPop(out DirectoryNode? current)) {
            foreach (Node child in current.Children.Where(child => includeHidden || !child.IsHidden)) {
                if (child is FileNode file) {
                    files++;
                    length += file.Length;
                    if (file.Content is not null) {
                        blobs.Add(file.Content);
                    }
                } else if (child is DirectoryNode subdirectory) {
                    directories++;
                    if (recursive) {
                        pending.Push(subdirectory);
                    }
                }
            }
        }

        return new DirectoryStatistics(files, directories, length, blobs.Sum(GetSizeOnDisk));
    }

    private static int GetHeight(Node node) {
        int children = node is DirectoryNode directory ? directory.Children.Select(GetHeight).DefaultIfEmpty().Max() : 0;
        return children + 1;
    }

    private long GetSizeOnDisk(Blob? blob) {
        return blob is null ? 0 : blob.ClusterCount * session.Blobs.ClusterSize;
    }
}
