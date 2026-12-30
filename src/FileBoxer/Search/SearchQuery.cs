namespace FileBoxer.Search;

/// <summary>How the pattern of a search is interpreted.</summary>
public enum PatternType {
    /// <summary>
    /// <c>*</c> matches any text and <c>?</c> any character. Several patterns can be separated with <c>;</c>, as in <c>*.jpg;*.png</c>.
    /// A pattern with a <c>/</c> is compared with the path relative to the search directory, where <c>**</c> matches any number
    /// of directories, as in <c>photos/**/*.jpg</c>.
    /// </summary>
    Wildcard,

    /// <summary>A .NET regular expression, compared with the name. It can match just a part of it.</summary>
    Regex,

    /// <summary>The name contains the pattern.</summary>
    Contains,

    /// <summary>The name is the same as the pattern.</summary>
    Exact
}

/// <summary>Describes what to look for in a virtual disk.</summary>
/// <example>
/// <code>
/// IReadOnlyList&lt;VirtualEntry&gt; largePhotos = disk.Finder.Find(new SearchQuery("*.jpg;*.png") {
///     Directory = "/photos",
///     Filters = [SizeFilter.AtLeast(1024 * 1024), DateFilter.On(DateField.Created, new DateOnly(2024, 8, 1))]
/// });
/// </code>
/// </example>
/// <param name="Pattern">The pattern that the names must match. The default matches everything.</param>
public sealed record SearchQuery(string Pattern = "*") {
    /// <summary>Gets the directory to search.</summary>
    public DiskPath Directory { get; init; } = DiskPath.Root;

    /// <summary>Gets how <see cref="Pattern"/> is interpreted.</summary>
    public PatternType PatternType { get; init; } = PatternType.Wildcard;

    /// <summary>Gets a value indicating whether upper and lower case are the same. The default is <see langword="true"/>.</summary>
    public bool IgnoreCase { get; init; } = true;

    /// <summary>Gets a value indicating whether subdirectories are searched too. The default is <see langword="true"/>.</summary>
    public bool Recursive { get; init; } = true;

    /// <summary>
    /// Gets a value indicating whether hidden entries, and the contents of hidden directories, are included.
    /// </summary>
    public bool IncludeHidden { get; init; }

    /// <summary>Gets the kind of entry to look for, or <see langword="null"/> for files and directories.</summary>
    public EntryKind? Kind { get; init; }

    /// <summary>Gets the maximum number of results. The search stops as soon as it is reached.</summary>
    public int MaximumResults { get; init; } = int.MaxValue;

    /// <summary>Gets the additional conditions. An entry must meet all of them.</summary>
    public IReadOnlyList<IEntryFilter> Filters { get; init; } = [];
}
