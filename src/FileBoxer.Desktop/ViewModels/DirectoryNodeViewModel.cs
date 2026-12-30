using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace FileBoxer.Desktop.ViewModels;

/// <summary>Something that can be opened from the folder tree.</summary>
internal abstract partial class TreeNodeViewModel : ViewModelBase {
    [ObservableProperty]
    public partial string Name { get; set; } = "";

    [ObservableProperty]
    public partial bool IsExpanded { get; set; }

    public abstract string IconKey { get; }

    public virtual bool IsDimmed => false;

    public ObservableCollection<DirectoryNodeViewModel> Children { get; } = [];
}

/// <summary>The recycle bin in the folder tree.</summary>
internal sealed class RecycleBinNodeViewModel : TreeNodeViewModel {
    public override string IconKey => "RecycleBinIcon";
}

/// <summary>A directory in the folder tree.</summary>
internal sealed class DirectoryNodeViewModel : TreeNodeViewModel {
    private readonly bool _isHidden;

    public DirectoryNodeViewModel(DiskPath path, string name, bool isHidden = false) {
        Path = path;
        Name = name;
        _isHidden = isHidden;
        IsExpanded = path.IsRoot;
    }

    public DiskPath Path { get; }

    public override string IconKey => Path.IsRoot ? "DiskIcon" : "FolderIcon";

    public override bool IsDimmed => _isHidden;

    /// <summary>Updates the children to match the disk. Nodes that still exist are kept, so they stay expanded.</summary>
    public void Synchronise(VirtualDisk disk, bool showHidden) {
        List<VirtualEntry> directories = [.. disk.Files.List(Path, showHidden).Where(entry => entry.Kind == EntryKind.Directory)];
        for (int i = 0; i < directories.Count; i++) {
            VirtualEntry entry = directories[i];
            int current = IndexOf(entry, i);
            if (current < 0) {
                Children.Insert(i, new DirectoryNodeViewModel(entry.Path, entry.Name, entry.IsHidden));
            } else if (current != i) {
                Children.Move(current, i);
            }

            Children[i].Synchronise(disk, showHidden);
        }

        while (Children.Count > directories.Count) {
            Children.RemoveAt(Children.Count - 1);
        }
    }

    /// <summary>Expands the nodes above a directory and returns its node, or the closest one that exists.</summary>
    public DirectoryNodeViewModel Reveal(DiskPath path) {
        DirectoryNodeViewModel node = this;
        foreach (string segment in path.Segments) {
            DirectoryNodeViewModel? child = node.Children.FirstOrDefault(child => child.Path.Name == segment);
            if (child is null) {
                break;
            }

            node.IsExpanded = true;
            node = child;
        }

        return node;
    }

    private int IndexOf(VirtualEntry entry, int start) {
        for (int i = start; i < Children.Count; i++) {
            if (Children[i].Path == entry.Path && Children[i]._isHidden == entry.IsHidden) {
                return i;
            }
        }

        return -1;
    }
}
