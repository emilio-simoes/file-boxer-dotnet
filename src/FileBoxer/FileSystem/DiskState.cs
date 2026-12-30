using FileBoxer.Storage;

namespace FileBoxer.FileSystem;

/// <summary>Everything about a disk that can change and is saved with each commit.</summary>
internal sealed class DiskState {
    public required string Label { get; set; }

    public required string Owner { get; set; }

    public required long MaximumLength { get; set; }

    public byte[] ApplicationData { get; set; } = [];

    public required DirectoryNode Root { get; set; }

    public List<RecycledNode> RecycleBin { get; } = [];

    /// <summary>Lists every node, including the ones in the recycle bin.</summary>
    public IEnumerable<Node> AllNodes() {
        return Root.SelfAndDescendants().Concat(RecycleBin.SelectMany(item => item.Node.SelfAndDescendants()));
    }

    /// <summary>Lists the contents in use, each one once.</summary>
    public IEnumerable<Blob> Blobs() {
        return AllNodes().OfType<FileNode>().Select(file => file.Content).OfType<Blob>().Distinct();
    }
}
