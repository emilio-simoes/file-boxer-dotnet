namespace FileBoxer.Desktop.Services;

/// <summary>How the contents of a directory are shown.</summary>
internal enum ViewMode {
    LargeIcons,
    SmallIcons,
    List,
    Details,
    Tiles
}

/// <summary>What the application remembers between executions.</summary>
internal sealed record AppSettings {
    public const int MaximumRecentFiles = 9;

    /// <summary>Gets the name of the language, or null to follow the system.</summary>
    public string? Language { get; init; }

    public bool ShowHidden { get; init; }

    /// <summary>Gets a value indicating whether a double click on a file shows its properties instead of extracting it.</summary>
    public bool DoubleClickShowsProperties { get; init; }

    public bool DebugMode { get; init; }

    public bool SaveLogOnExit { get; init; }

    /// <summary>Gets the folder for logs and error reports.</summary>
    public string LogFolder { get; init; } = DefaultLogFolder;

    /// <summary>Gets a value indicating whether new disks are created with a single form instead of a wizard.</summary>
    public bool AdvancedMode { get; init; }

    public bool OfferErrorReports { get; init; } = true;

    public ViewMode ViewMode { get; init; } = ViewMode.Details;

    public bool ShowFolderTree { get; init; } = true;

    public IReadOnlyList<string> RecentFiles { get; init; } = [];

    public double WindowWidth { get; init; } = 1000;

    public double WindowHeight { get; init; } = 650;

    public bool IsWindowMaximized { get; init; }

    public static string DefaultFolder { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify), "FileBoxer");

    private static string DefaultLogFolder { get; } = Path.Combine(DefaultFolder, "logs");

    /// <summary>Puts a file at the start of the recent ones.</summary>
    public AppSettings WithRecentFile(string path) {
        return this with { RecentFiles = [.. RecentFiles.Where(file => file != path).Prepend(path).Take(MaximumRecentFiles)] };
    }

    public AppSettings WithoutRecentFile(string path) {
        return this with { RecentFiles = [.. RecentFiles.Where(file => file != path)] };
    }
}
