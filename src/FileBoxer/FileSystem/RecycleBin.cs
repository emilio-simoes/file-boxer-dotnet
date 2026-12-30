namespace FileBoxer.FileSystem;

/// <inheritdoc/>
internal sealed class RecycleBin(DiskSession session, FileTree tree) : IRecycleBin {
    public IReadOnlyList<RecycledEntry> List() {
        return session.Read(() => session.State.RecycleBin.OrderByDescending(item => item.RecycledOn).Select(ToEntry).ToList());
    }

    public RecycledEntry Recycle(DiskPath path, bool force = false) {
        return session.Change(() => {
            Node node = tree.Get(path);
            if (path.IsRoot) {
                throw new InvalidDiskOperationException("The root directory cannot be sent to the recycle bin.");
            }

            if (!force) {
                FileTree.EnsureNotReadOnly(node);
            }

            tree.Detach(node);
            RecycledNode item = new(Guid.NewGuid(), path, session.Now, node);
            session.State.RecycleBin.Add(item);
            session.Report(DiskChange.Recycled, path);
            return ToEntry(item);
        });
    }

    public VirtualEntry Restore(Guid id, DiskPath? destination = null) {
        return session.Change(() => {
            RecycledNode item = Get(id);
            DiskPath path = destination ?? item.OriginalPath;
            if (tree.Find(path) is not null) {
                throw new EntryAlreadyExistsException(path);
            }

            item.Node.Name = path.Name;
            tree.Attach(tree.EnsureDirectory(path.Parent), item.Node);
            session.State.RecycleBin.Remove(item);
            session.Report(DiskChange.Restored, item.OriginalPath, path);
            return tree.ToEntry(item.Node, path);
        });
    }

    public void Delete(Guid id) {
        session.Change(() => {
            RecycledNode item = Get(id);
            session.State.RecycleBin.Remove(item);
            session.Report(DiskChange.Deleted, item.OriginalPath);
        });
    }

    public int Empty() {
        return session.Change(() => {
            int count = session.State.RecycleBin.Count;
            foreach (RecycledNode item in session.State.RecycleBin) {
                session.Report(DiskChange.Deleted, item.OriginalPath);
            }

            session.State.RecycleBin.Clear();
            return count;
        });
    }

    private RecycledNode Get(Guid id) {
        return session.State.RecycleBin.Find(item => item.Id == id) ??
            throw new EntryNotFoundException(DiskPath.Root, $"There is no entry '{id}' in the recycle bin.");
    }

    private RecycledEntry ToEntry(RecycledNode item) {
        long length = item.Node.SelfAndDescendants().OfType<FileNode>().Sum(file => file.Length);
        return new RecycledEntry(item.Id, tree.ToEntry(item.Node, item.OriginalPath), item.RecycledOn, length);
    }
}
