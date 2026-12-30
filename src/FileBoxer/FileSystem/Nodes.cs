using FileBoxer.Storage;

namespace FileBoxer.FileSystem;

/// <summary>A file or directory in the in-memory tree.</summary>
internal abstract class Node {
    public required string Name { get; set; }

    public DirectoryNode? Parent { get; set; }

    public EntryAttributes Attributes { get; set; }

    public string Owner { get; set; } = "";

    public DateTimeOffset CreatedOn { get; set; }

    public DateTimeOffset ModifiedOn { get; set; }

    public DateTimeOffset AccessedOn { get; set; }

    public bool IsReadOnly => (Attributes & EntryAttributes.ReadOnly) != 0;

    public bool IsHidden => (Attributes & EntryAttributes.Hidden) != 0;

    public DiskPath GetPath() {
        return Parent is null ? DiskPath.Root : Parent.GetPath().Append(Name);
    }

    /// <summary>Lists this node and everything below it, parents first.</summary>
    public IEnumerable<Node> SelfAndDescendants() {
        Stack<Node> stack = new([this]);
        while (stack.TryPop(out Node? node)) {
            yield return node;
            if (node is DirectoryNode directory) {
                foreach (Node child in directory.Children) {
                    stack.Push(child);
                }
            }
        }
    }

    /// <summary>Creates a copy without a parent, sharing the contents of the files.</summary>
    public abstract Node Clone();

    protected T CopyPropertiesTo<T>(T target) where T : Node {
        target.Attributes = Attributes;
        target.Owner = Owner;
        target.CreatedOn = CreatedOn;
        target.ModifiedOn = ModifiedOn;
        target.AccessedOn = AccessedOn;
        return target;
    }
}

/// <summary>A file in the in-memory tree.</summary>
internal sealed class FileNode : Node {
    /// <summary>Gets or sets the contents, or null if the file is empty.</summary>
    public Blob? Content { get; set; }

    public long Length => Content?.Length ?? 0;

    public override Node Clone() {
        return CopyPropertiesTo(new FileNode { Name = Name, Content = Content });
    }
}

/// <summary>A directory in the in-memory tree.</summary>
internal sealed class DirectoryNode : Node {
    private readonly Dictionary<string, Node> _children = new(StringComparer.Ordinal);

    public IReadOnlyCollection<Node> Children => _children.Values;

    public Node? Find(string name) {
        return _children.GetValueOrDefault(name);
    }

    public bool TryAdd(Node child) {
        if (!_children.TryAdd(child.Name, child)) {
            return false;
        }

        child.Parent = this;
        return true;
    }

    public void Remove(Node child) {
        _children.Remove(child.Name);
        child.Parent = null;
    }

    public void Clear() {
        _children.Clear();
    }

    public override Node Clone() {
        DirectoryNode copy = CopyPropertiesTo(new DirectoryNode { Name = Name });
        foreach (Node child in Children) {
            copy.TryAdd(child.Clone());
        }

        return copy;
    }
}

/// <summary>A deleted entry that can still be restored.</summary>
internal sealed record RecycledNode(Guid Id, DiskPath OriginalPath, DateTimeOffset RecycledOn, Node Node);
