using FileBoxer.FileSystem;

namespace FileBoxer.Cli;

/// <summary>Converts library objects to what is shown, both as JSON and as text.</summary>
internal static class Views {
    private const string DateFormat = "yyyy-MM-dd HH:mm";

    public static object ToJson(VirtualEntry entry) {
        return new {
            Path = entry.Path.Value,
            entry.Name,
            Type = entry.Kind,
            Length = (entry as FileEntry)?.Length,
            SizeOnDisk = (entry as FileEntry)?.SizeOnDisk,
            entry.IsHidden,
            entry.IsReadOnly,
            entry.Owner,
            entry.CreatedOn,
            entry.ModifiedOn,
            entry.AccessedOn
        };
    }

    public static object ToJson(RecycledEntry item) {
        return new { item.Id, OriginalPath = item.OriginalPath.Value, Type = item.Entry.Kind, item.RecycledOn, item.Length };
    }

    public static string FormatDate(DateTimeOffset date) {
        return date.ToLocalTime().ToString(DateFormat, System.Globalization.CultureInfo.InvariantCulture);
    }

    public static string FormatSize(long bytes) {
        return ByteSize.Format(bytes, System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>Formats an entry as a line of a detailed list.</summary>
    public static string ToLine(VirtualEntry entry, string name) {
        string type = entry.Kind == EntryKind.Directory ? "d" : "-";
        string size = entry is FileEntry file ? FormatSize(file.Length) : "";
        return $"{type}{(entry.IsReadOnly ? "r" : "-")}{(entry.IsHidden ? "h" : "-")}  {size,10}  {FormatDate(entry.ModifiedOn)}  {name}";
    }

    public static void WriteProperties(TextWriter output, params (string Name, object? Value)[] properties) {
        int width = properties.Max(property => property.Name.Length) + 1;
        foreach ((string name, object? value) in properties) {
            output.WriteLine($"{(name + ":").PadRight(width)} {value}");
        }
    }
}
