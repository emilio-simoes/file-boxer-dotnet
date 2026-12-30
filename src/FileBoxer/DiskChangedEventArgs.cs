namespace FileBoxer;

/// <summary>What happened to an entry.</summary>
public enum DiskChange {
    /// <summary>A file or directory was created or imported.</summary>
    Created,

    /// <summary>The contents, attributes or dates of an entry changed.</summary>
    Modified,

    /// <summary>An entry was permanently deleted.</summary>
    Deleted,

    /// <summary>An entry got a new name.</summary>
    Renamed,

    /// <summary>An entry was copied.</summary>
    Copied,

    /// <summary>An entry was moved.</summary>
    Moved,

    /// <summary>An entry was sent to the recycle bin.</summary>
    Recycled,

    /// <summary>An entry was restored from the recycle bin.</summary>
    Restored,

    /// <summary>The disk was formatted.</summary>
    Formatted
}

/// <summary>Describes a change that was saved to a virtual disk.</summary>
/// <param name="change">What happened.</param>
/// <param name="path">The path of the entry before the change.</param>
/// <param name="newPath">The path of the entry after the change, if it is different.</param>
public sealed class DiskChangedEventArgs(DiskChange change, DiskPath path, DiskPath? newPath = null) : EventArgs {
    /// <summary>Gets what happened.</summary>
    public DiskChange Change { get; } = change;

    /// <summary>Gets the path of the entry before the change.</summary>
    public DiskPath Path { get; } = path;

    /// <summary>Gets the path of the entry after it was renamed, copied, moved or restored.</summary>
    public DiskPath? NewPath { get; } = newPath;
}
