using System.Text.RegularExpressions;

namespace FileBoxer.Search;

/// <summary>Decides whether the location of an entry matches a pattern. It is created once for each search.</summary>
internal abstract class PatternMatcher {
    /// <summary>Checks an entry.</summary>
    /// <param name="segments">The names from the search directory down to the entry, which is the last one.</param>
    public abstract bool IsMatch(IReadOnlyList<string> segments);

    public static PatternMatcher Create(SearchQuery query) {
        StringComparison comparison = query.IgnoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return query.PatternType switch {
            PatternType.Wildcard => new WildcardMatcher(query.Pattern, query.IgnoreCase),
            PatternType.Regex    => new RegexMatcher(query.Pattern, query.IgnoreCase),
            PatternType.Contains => new NameMatcher(name => name.Contains(query.Pattern, comparison)),
            PatternType.Exact    => new NameMatcher(name => name.Equals(query.Pattern, comparison)),
            _                    => throw new ArgumentOutOfRangeException(nameof(query))
        };
    }

    private sealed class NameMatcher(Func<string, bool> isMatch) : PatternMatcher {
        public override bool IsMatch(IReadOnlyList<string> segments) {
            return isMatch(segments[^1]);
        }
    }

    private sealed class RegexMatcher : PatternMatcher {
        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(1);

        private readonly Regex _regex;

        public RegexMatcher(string pattern, bool ignoreCase) {
            RegexOptions options = RegexOptions.CultureInvariant | (ignoreCase ? RegexOptions.IgnoreCase : RegexOptions.None);
            try {
                // This engine takes linear time, no matter how complex the expression is.
                _regex = new Regex(pattern, options | RegexOptions.NonBacktracking, Timeout);
            } catch (NotSupportedException) {
                // Look-arounds and back-references need the traditional engine.
                _regex = new Regex(pattern, options, Timeout);
            }
        }

        public override bool IsMatch(IReadOnlyList<string> segments) {
            try {
                return _regex.IsMatch(segments[^1]);
            } catch (RegexMatchTimeoutException e) {
                throw new ArgumentException("The regular expression takes too long to evaluate.", e);
            }
        }
    }

    private sealed class WildcardMatcher : PatternMatcher {
        private const string AnyDirectories = "**";

        private readonly string[][] _patterns;
        private readonly bool _ignoreCase;

        public WildcardMatcher(string pattern, bool ignoreCase) {
            _ignoreCase = ignoreCase;
            _patterns = pattern.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(Split).ToArray();
        }

        public override bool IsMatch(IReadOnlyList<string> segments) {
            foreach (string[] pattern in _patterns) {
                if (MatchSegments(pattern, segments)) {
                    return true;
                }
            }

            return false;
        }

        private static string[] Split(string pattern) {
            // A pattern without directories applies at any depth.
            return pattern.Contains(DiskPath.Separator) ?
                pattern.Split(DiskPath.Separator, StringSplitOptions.RemoveEmptyEntries) :
                [AnyDirectories, pattern];
        }

        // Both methods go back only to the last star, so they never take exponential time.
        private bool MatchSegments(string[] pattern, IReadOnlyList<string> segments) {
            int p = 0, s = 0, star = -1, restart = 0;
            while (s < segments.Count) {
                if (p < pattern.Length && pattern[p] == AnyDirectories) {
                    star = p++;
                    restart = s;
                } else if (p < pattern.Length && MatchName(pattern[p], segments[s])) {
                    p++;
                    s++;
                } else if (star >= 0) {
                    p = star + 1;
                    s = ++restart;
                } else {
                    return false;
                }
            }

            while (p < pattern.Length && pattern[p] == AnyDirectories) {
                p++;
            }

            return p == pattern.Length;
        }

        private bool MatchName(string pattern, string name) {
            int p = 0, n = 0, star = -1, restart = 0;
            while (n < name.Length) {
                if (p < pattern.Length && pattern[p] == '*') {
                    star = p++;
                    restart = n;
                } else if (p < pattern.Length && pattern[p] == '?') {
                    p++;
                    // Characters such as emoji take two positions.
                    n += char.IsHighSurrogate(name[n]) && n + 1 < name.Length ? 2 : 1;
                } else if (p < pattern.Length && AreEqual(pattern[p], name[n])) {
                    p++;
                    n++;
                } else if (star >= 0) {
                    p = star + 1;
                    n = ++restart;
                } else {
                    return false;
                }
            }

            while (p < pattern.Length && pattern[p] == '*') {
                p++;
            }

            return p == pattern.Length;
        }

        private bool AreEqual(char left, char right) {
            return left == right || (_ignoreCase && char.ToUpperInvariant(left) == char.ToUpperInvariant(right));
        }
    }
}
