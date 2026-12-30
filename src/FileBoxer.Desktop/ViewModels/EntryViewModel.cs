using CommunityToolkit.Mvvm.ComponentModel;
using FileBoxer.Desktop.Localization;
using FileBoxer.FileSystem;

namespace FileBoxer.Desktop.ViewModels;

/// <summary>A file or directory in a list. It can also be something in the recycle bin.</summary>
internal sealed partial class EntryViewModel : ViewModelBase {
    private static readonly Dictionary<string, string> IconsByExtension = CreateIcons(
        ("ImageFileIcon", ".jpg .jpeg .png .gif .bmp .svg .webp .tif .tiff .heic .ico"),
        ("AudioFileIcon", ".mp3 .flac .wav .ogg .opus .m4a .wma .aac"),
        ("VideoFileIcon", ".mp4 .mkv .avi .mov .webm .wmv .mpg .mpeg"),
        ("ArchiveFileIcon", ".zip .7z .rar .gz .xz .zst .tar .bz2 .fbox .fbak"),
        ("TextFileIcon", ".txt .md .log .csv .json .xml .yml .yaml .doc .docx .odt .pdf .rtf .html .cs .js .ts .py .java .c .cpp .h .sh"));

    public EntryViewModel(VirtualEntry entry) {
        Entry = entry;
        NewName = entry.Name;
        Length = (entry as FileEntry)?.Length;
    }

    public EntryViewModel(RecycledEntry item) : this(item.Entry) {
        RecycledId = item.Id;
        RecycledOn = item.RecycledOn;
        Length = item.Length;
    }

    public VirtualEntry Entry { get; }

    /// <summary>Gets the identifier in the recycle bin, or null if the entry is not there.</summary>
    public Guid? RecycledId { get; }

    public DateTimeOffset? RecycledOn { get; }

    public bool IsRecycled => RecycledId is not null;

    public string Name => Entry.Name;

    public string Path => Entry.Path.Value;

    public bool IsDirectory => Entry.Kind == EntryKind.Directory;

    public bool IsHidden => Entry.IsHidden;

    public long? Length { get; }

    public string SizeText => Length is { } length ? Formatting.Size(length) : "";

    public string TypeText {
        get {
            if (IsDirectory) {
                return Localizer.Get("Folder");
            }

            string extension = System.IO.Path.GetExtension(Name).TrimStart('.');
            return extension.Length == 0 ? Localizer.Get("File") : Localizer.Get("FileType", extension.ToUpperInvariant());
        }
    }

    /// <summary>Gets the date in the list, which for recycled entries is when they were deleted.</summary>
    public DateTimeOffset Date => RecycledOn ?? Entry.ModifiedOn;

    public string DateText => Formatting.Date(Date);

    public string Details => IsDirectory ? TypeText : $"{TypeText}, {SizeText}";

    public string ToolTip => $"{Path}\n{Details}\n{DateText}";

    public string IconKey => IsDirectory ? "FolderIcon" : IconsByExtension.GetValueOrDefault(System.IO.Path.GetExtension(Name), "FileIcon");

    [ObservableProperty]
    public partial bool IsRenaming { get; set; }

    [ObservableProperty]
    public partial string NewName { get; set; }

    private static Dictionary<string, string> CreateIcons(params (string Icon, string Extensions)[] groups) {
        return groups.SelectMany(group => group.Extensions.Split(' ').Select(extension => (extension, group.Icon)))
            .ToDictionary(pair => pair.extension, pair => pair.Icon, StringComparer.OrdinalIgnoreCase);
    }
}
