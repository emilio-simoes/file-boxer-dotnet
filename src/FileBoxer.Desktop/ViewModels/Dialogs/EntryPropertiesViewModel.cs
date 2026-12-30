using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FileBoxer.Desktop.Localization;
using FileBoxer.FileSystem;

namespace FileBoxer.Desktop.ViewModels.Dialogs;

/// <summary>Shows the properties of a file or directory, and changes its name and attributes.</summary>
internal sealed partial class EntryPropertiesViewModel : DialogViewModel {
    private readonly VirtualDisk _disk;
    private readonly VirtualEntry _entry;
    private readonly bool _isRecycled;

    public EntryPropertiesViewModel(VirtualDisk disk, EntryViewModel entry) {
        _disk = disk;
        _entry = entry.Entry;
        _isRecycled = entry.IsRecycled;
        Name = _entry.Path.IsRoot ? disk.Info.Label : _entry.Name;
        IsHidden = _entry.IsHidden;
        IsReadOnly = _entry.IsReadOnly;
        TypeText = entry.TypeText;
        IconKey = entry.IconKey;
        if (_entry is FileEntry file) {
            Size = Formatting.ExactSize(file.Length);
            SizeOnDisk = Formatting.ExactSize(file.SizeOnDisk);
            Compressed = Formatting.YesOrNo(file.IsCompressed);
        } else if (_isRecycled) {
            Size = Formatting.ExactSize(entry.Length ?? 0);
        } else {
            DirectoryStatistics statistics = disk.Files.GetStatistics(_entry.Path);
            Size = Formatting.ExactSize(statistics.Length);
            SizeOnDisk = Formatting.ExactSize(statistics.SizeOnDisk);
            Contents = Localizer.Get("FolderContents", statistics.Files, statistics.Directories);
        }
    }

    public override string Title => Localizer.Get("PropertiesOf", Name);

    public string IconKey { get; }

    public bool CanEdit => !_isRecycled && !_disk.IsReadOnly && !_entry.Path.IsRoot;

    [ObservableProperty]
    public partial string Name { get; set; }

    [ObservableProperty]
    public partial bool IsHidden { get; set; }

    [ObservableProperty]
    public partial bool IsReadOnly { get; set; }

    public string TypeText { get; }

    public string Location => _entry.Path.Parent.Value;

    public string Size { get; }

    public string SizeOnDisk { get; } = "";

    public string Contents { get; } = "";

    public string Compressed { get; } = "";

    public string Encrypted => Formatting.YesOrNo(_disk.Info.IsEncrypted);

    public string Owner => _entry.Owner;

    public string Created => Formatting.Date(_entry.CreatedOn);

    public string Modified => Formatting.Date(_entry.ModifiedOn);

    public string Accessed => Formatting.Date(_entry.AccessedOn);

    [RelayCommand]
    private void Accept() {
        EntryAttributes attributes = (IsHidden ? EntryAttributes.Hidden : 0) | (IsReadOnly ? EntryAttributes.ReadOnly : 0);
        bool isRenamed = Name != _entry.Name;
        if (!CanEdit || (!isRenamed && attributes == _entry.Attributes)) {
            Close();
            return;
        }

        try {
            using DiskTransaction transaction = _disk.BeginTransaction();
            DiskPath path = _entry.Path;
            if (attributes != _entry.Attributes) {
                _disk.Files.SetAttributes(path, attributes);
            }

            if (isRenamed) {
                _disk.Files.Rename(path, Name);
            }

            transaction.Commit();
            CloseAccepted();
        } catch (Exception e) when (ErrorMessages.IsExpected(e)) {
            Error = ErrorMessages.Describe(e);
        }
    }
}
