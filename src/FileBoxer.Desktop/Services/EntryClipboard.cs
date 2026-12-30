using FileBoxer.Desktop.ViewModels;

namespace FileBoxer.Desktop.Services;

/// <summary>Remembers what was cut or copied. It is shared by all the open disks, so entries can go from one to another.</summary>
internal sealed class EntryClipboard {
    public event EventHandler? Changed;

    public DiskViewModel? Source { get; private set; }

    public IReadOnlyList<DiskPath> Paths { get; private set; } = [];

    public bool IsCut { get; private set; }

    public bool IsEmpty => Paths.Count == 0;

    public void Set(DiskViewModel source, IReadOnlyList<DiskPath> paths, bool isCut) {
        Source = source;
        Paths = paths;
        IsCut = isCut;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Clear() {
        Source = null;
        Paths = [];
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Clears the clipboard if its contents are from a disk that is going to be closed.</summary>
    public void Forget(DiskViewModel source) {
        if (Source == source) {
            Clear();
        }
    }
}
