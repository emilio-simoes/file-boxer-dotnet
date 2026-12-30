using FileBoxer.Storage;

namespace FileBoxer.FileSystem;

/// <inheritdoc/>
internal sealed class VirtualFileSystem(DiskSession session, FileTree tree) : IVirtualFileSystem {
    public bool Exists(DiskPath path) {
        return session.Read(() => tree.Find(path) is not null);
    }

    public bool FileExists(DiskPath path) {
        return session.Read(() => tree.Find(path) is FileNode);
    }

    public bool DirectoryExists(DiskPath path) {
        return session.Read(() => tree.Find(path) is DirectoryNode);
    }

    public VirtualEntry GetEntry(DiskPath path) {
        return session.Read(() => tree.ToEntry(tree.Get(path), path));
    }

    public FileEntry GetFile(DiskPath path) {
        return session.Read(() => (FileEntry)tree.ToEntry(tree.GetFile(path), path));
    }

    public DirectoryEntry GetDirectory(DiskPath path) {
        return session.Read(() => (DirectoryEntry)tree.ToEntry(tree.GetDirectory(path), path));
    }

    public IReadOnlyList<VirtualEntry> List(DiskPath directory, bool includeHidden = false) {
        return session.Read(() => tree.GetDirectory(directory)
            .Children
            .Where(child => includeHidden || !child.IsHidden)
            .OrderBy(child => child is FileNode)
            .ThenBy(child => child.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(child => child.Name, StringComparer.Ordinal)
            .Select(child => tree.ToEntry(child, directory.Append(child.Name)))
            .ToList());
    }

    public DirectoryStatistics GetStatistics(DiskPath directory, bool recursive = true, bool includeHidden = true) {
        return session.Read(() => tree.GetStatistics(tree.GetDirectory(directory), recursive, includeHidden));
    }

    public DirectoryEntry CreateDirectory(DiskPath path) {
        return session.Change(() => (DirectoryEntry)tree.ToEntry(tree.EnsureDirectory(path), path));
    }

    public Stream OpenRead(DiskPath path) {
        return session.Read(() => {
            FileNode file = tree.GetFile(path);
            file.AccessedOn = session.Now;
            return file.Content is null ? new MemoryStream([], false) : session.OpenRead(file.Content);
        });
    }

    public FileEntry WriteFile(DiskPath path, Stream content, bool overwrite = false, CancellationToken cancellationToken = default) {
        ArgumentNullException.ThrowIfNull(content);
        return session.Change(() => (FileEntry)tree.ToEntry(
            FileWriter.Write(session, tree, path, content, overwrite, null, cancellationToken), path));
    }

    public void Delete(DiskPath path, bool recursive = false, bool force = false) {
        session.Change(() => {
            Node node = tree.Get(path);
            if (path.IsRoot) {
                throw new InvalidDiskOperationException("The root directory cannot be deleted.");
            }

            if (!recursive && node is DirectoryNode { Children.Count: > 0 }) {
                throw new InvalidDiskOperationException($"The directory '{path}' is not empty.");
            }

            if (!force) {
                FileTree.EnsureNotReadOnly(node);
            }

            tree.Detach(node);
            session.Report(DiskChange.Deleted, path);
        });
    }

    public VirtualEntry Rename(DiskPath path, string newName) {
        newName = DiskPath.NormalizeName(newName);
        return session.Change(() => {
            Node node = tree.Get(path);
            DirectoryNode parent = node.Parent ?? throw new InvalidDiskOperationException("The root directory cannot be renamed.");
            DiskPath newPath = path.Parent.Append(newName);
            if (newPath == path) {
                return tree.ToEntry(node, path);
            }

            if (parent.Find(newName) is not null) {
                throw new EntryAlreadyExistsException(newPath);
            }

            tree.Detach(node);
            node.Name = newName;
            tree.Attach(parent, node);
            session.Report(DiskChange.Renamed, path, newPath);
            return tree.ToEntry(node, newPath);
        });
    }

    public VirtualEntry Copy(DiskPath source, DiskPath destination, bool overwrite = false) {
        return Relocate(source, destination, overwrite, false);
    }

    public VirtualEntry Move(DiskPath source, DiskPath destination, bool overwrite = false) {
        return Relocate(source, destination, overwrite, true);
    }

    public VirtualEntry SetAttributes(DiskPath path, EntryAttributes attributes) {
        const EntryAttributes All = EntryAttributes.ReadOnly | EntryAttributes.Hidden;
        if ((attributes & ~All) != 0) {
            throw new ArgumentOutOfRangeException(nameof(attributes));
        }

        return session.Change(() => {
            Node node = tree.Get(path);
            if (path.IsRoot) {
                throw new InvalidDiskOperationException("The attributes of the root directory cannot be changed.");
            }

            node.Attributes = attributes;
            session.Report(DiskChange.Modified, path);
            return tree.ToEntry(node, path);
        });
    }

    public VirtualEntry SetDates(DiskPath path, DateTimeOffset? createdOn = null, DateTimeOffset? modifiedOn = null) {
        return session.Change(() => {
            Node node = tree.Get(path);
            node.CreatedOn = createdOn?.ToUniversalTime() ?? node.CreatedOn;
            node.ModifiedOn = modifiedOn?.ToUniversalTime() ?? node.ModifiedOn;
            session.Report(DiskChange.Modified, path);
            return tree.ToEntry(node, path);
        });
    }

    private VirtualEntry Relocate(DiskPath source, DiskPath destination, bool overwrite, bool moving) {
        return session.Change(() => {
            Node node = tree.Get(source);
            if (source == destination || destination.IsDescendantOf(source) || source.IsDescendantOf(destination)) {
                throw new InvalidDiskOperationException($"'{source}' cannot be moved or copied to '{destination}'.");
            }

            DirectoryNode parent = tree.GetDirectory(destination.Parent);
            Node? existing = parent.Find(destination.Name);
            if (existing is not null) {
                if (!overwrite) {
                    throw new EntryAlreadyExistsException(destination);
                }

                EnsureCanMerge(node, existing, destination);
            }

            Node incoming = moving ? node : node.Clone();
            if (moving) {
                tree.Detach(node);
            }

            incoming.Name = destination.Name;
            Merge(parent, incoming, existing);
            session.Report(moving ? DiskChange.Moved : DiskChange.Copied, source, destination);
            return tree.ToEntry(tree.Get(destination), destination);
        });
    }

    /// <summary>Checks the whole merge before anything changes.</summary>
    private static void EnsureCanMerge(Node source, Node target, DiskPath path) {
        switch (source, target) {
            case (FileNode, FileNode):
                if (target.IsReadOnly) {
                    throw new ReadOnlyEntryException(path);
                }

                break;
            case (DirectoryNode sourceDirectory, DirectoryNode targetDirectory):
                foreach (Node child in sourceDirectory.Children) {
                    if (targetDirectory.Find(child.Name) is { } conflict) {
                        EnsureCanMerge(child, conflict, path.Append(child.Name));
                    }
                }

                break;
            default:
                // A file cannot replace a directory, or the other way around.
                throw new EntryAlreadyExistsException(path);
        }
    }

    private void Merge(DirectoryNode parent, Node incoming, Node? existing) {
        if (incoming is DirectoryNode incomingDirectory && existing is DirectoryNode existingDirectory) {
            foreach (Node child in incomingDirectory.Children.ToList()) {
                incomingDirectory.Remove(child);
                Merge(existingDirectory, child, existingDirectory.Find(child.Name));
            }

            return;
        }

        if (existing is not null) {
            tree.Detach(existing);
        }

        tree.Attach(parent, incoming);
    }
}
