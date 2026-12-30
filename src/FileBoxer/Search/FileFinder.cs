using FileBoxer.FileSystem;

namespace FileBoxer.Search;

/// <summary>
/// Walks the in-memory tree once. The pattern is prepared a single time, whole branches are skipped when possible, and the
/// filters only see entries whose name already matched.
/// </summary>
internal sealed class FileFinder(DiskSession session, FileTree tree) : IFileFinder {
    public IReadOnlyList<VirtualEntry> Find(SearchQuery query, CancellationToken cancellationToken = default) {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentException.ThrowIfNullOrEmpty(query.Pattern, nameof(query));
        PatternMatcher matcher = PatternMatcher.Create(query);
        return session.Read(() => {
            List<VirtualEntry> results = [];
            Search(tree.GetDirectory(query.Directory), query.Directory, [], query, matcher, results, cancellationToken);
            return results;
        });
    }

    /// <summary>Searches a directory and returns false when there are enough results.</summary>
    private bool Search(DirectoryNode directory, DiskPath path, List<string> segments, SearchQuery query, PatternMatcher matcher,
        List<VirtualEntry> results, CancellationToken cancellationToken) {
        cancellationToken.ThrowIfCancellationRequested();
        foreach (Node child in directory.Children.OrderBy(child => child.Name, StringComparer.OrdinalIgnoreCase)
                     .ThenBy(child => child.Name, StringComparer.Ordinal)) {
            if (results.Count >= query.MaximumResults) {
                return false;
            }

            if (child.IsHidden && !query.IncludeHidden) {
                continue;
            }

            segments.Add(child.Name);
            DiskPath childPath = path.Append(child.Name);
            EntryKind kind = child is FileNode ? EntryKind.File : EntryKind.Directory;
            if ((query.Kind is null || query.Kind == kind) && matcher.IsMatch(segments)) {
                VirtualEntry entry = tree.ToEntry(child, childPath);
                if (query.Filters.All(filter => filter.Matches(entry))) {
                    results.Add(entry);
                }
            }

            bool shouldContinue = !query.Recursive || child is not DirectoryNode subdirectory ||
                Search(subdirectory, childPath, segments, query, matcher, results, cancellationToken);

            segments.RemoveAt(segments.Count - 1);
            if (!shouldContinue) {
                return false;
            }
        }

        return true;
    }
}
