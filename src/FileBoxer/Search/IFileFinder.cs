namespace FileBoxer.Search;

/// <summary>Searches for files and directories in a virtual disk.</summary>
public interface IFileFinder {
    /// <summary>Finds the entries that match a query.</summary>
    /// <param name="query">What to look for.</param>
    /// <param name="cancellationToken">Cancels the search.</param>
    /// <returns>The matching entries, sorted by path.</returns>
    /// <exception cref="EntryNotFoundException">The directory to search does not exist.</exception>
    /// <exception cref="ArgumentException">The pattern is not a valid regular expression.</exception>
    IReadOnlyList<VirtualEntry> Find(SearchQuery query, CancellationToken cancellationToken = default);
}
