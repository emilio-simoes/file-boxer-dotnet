namespace FileBoxer.Desktop.Localization;

/// <summary>Formats values in the current language.</summary>
internal static class Formatting {
    public static string Size(long bytes) {
        return ByteSize.Format(bytes, Localizer.Instance.Culture, Localizer.Get("SizeUnits").Split(','));
    }

    /// <summary>Formats a size with the exact number of bytes too.</summary>
    public static string ExactSize(long bytes) {
        return Localizer.Get("ExactSize", Size(bytes), bytes);
    }

    /// <summary>Converts a size written with the decimal comma, or with the French units, to the format that the library reads.</summary>
    public static string ToInvariantSize(string text) {
        return text.Replace(',', '.').Replace("o", "B", StringComparison.OrdinalIgnoreCase);
    }

    public static string Date(DateTimeOffset date) {
        return date.ToLocalTime().ToString("g", Localizer.Instance.Culture);
    }

    public static string YesOrNo(bool value) {
        return Localizer.Get(value ? "Yes" : "No");
    }
}
