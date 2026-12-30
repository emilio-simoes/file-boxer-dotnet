using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace FileBoxer;

/// <summary>
/// An absolute, normalised path inside a virtual disk. Paths use <c>/</c> as the separator and are case-sensitive.
/// </summary>
/// <remarks>
/// Relative input is interpreted from the root, repeated separators are collapsed, white space around each segment is
/// removed and <c>\</c> is accepted as an alternative separator on input. The <see langword="default"/> value is the root.
/// Because <c>..</c> and separators can never be part of a name, a path cannot escape the virtual disk.
/// </remarks>
/// <example>
/// <code>
/// DiskPath path = DiskPath.Parse("photos/2024/beach.jpg");
/// Console.WriteLine(path);        // /photos/2024/beach.jpg
/// Console.WriteLine(path.Name);   // beach.jpg
/// Console.WriteLine(path.Parent); // /photos/2024
/// </code>
/// </example>
public readonly struct DiskPath : IEquatable<DiskPath>, IComparable<DiskPath> {
    /// <summary>The character that separates the segments of a path.</summary>
    public const char Separator = '/';

    /// <summary>The maximum length of a single entry name, in UTF-8 bytes.</summary>
    public const int MaximumNameLength = 255;

    /// <summary>The maximum number of segments in a path.</summary>
    public const int MaximumDepth = 256;

    private static readonly char[] Separators = ['/', '\\'];

    private readonly string? _value;

    private DiskPath(string value) {
        _value = value.Length <= 1 ? null : value;
    }

    /// <summary>Gets the root directory path.</summary>
    public static DiskPath Root => default;

    /// <summary>Gets the full path as text. It always starts with <c>/</c>.</summary>
    public string Value => _value ?? "/";

    /// <summary>Gets a value indicating whether this is the root directory.</summary>
    public bool IsRoot => _value is null;

    /// <summary>Gets the last segment of the path, or an empty string for the root.</summary>
    public string Name => _value is null ? "" : _value[(_value.LastIndexOf(Separator) + 1)..];

    /// <summary>Gets the path of the containing directory. The parent of the root is the root.</summary>
    public DiskPath Parent => _value is null ? default : new DiskPath(_value[.._value.LastIndexOf(Separator)]);

    /// <summary>Gets the names that make up the path, from the root down. Empty for the root.</summary>
    public IReadOnlyList<string> Segments => _value is null ? [] : _value[1..].Split(Separator);

    /// <summary>Converts text to a path.</summary>
    /// <param name="path">The text to convert. <see langword="null"/> and empty text mean the root.</param>
    /// <returns>The normalised path.</returns>
    /// <exception cref="InvalidEntryPathException">The text contains an invalid name.</exception>
    public static DiskPath Parse(string? path) {
        if (!TryParse(path, out DiskPath result, out string? error)) {
            throw new InvalidEntryPathException(path ?? "", error);
        }

        return result;
    }

    /// <summary>Tries to convert text to a path.</summary>
    /// <param name="path">The text to convert.</param>
    /// <param name="result">The normalised path, or the root if the conversion failed.</param>
    /// <returns><see langword="true"/> if the text is a valid path.</returns>
    public static bool TryParse(string? path, out DiskPath result) {
        return TryParse(path, out result, out _);
    }

    /// <summary>Checks whether text can be used as the name of a file or directory.</summary>
    /// <param name="name">The name to check.</param>
    /// <returns><see langword="true"/> if the name is valid.</returns>
    public static bool IsValidName(string? name) {
        return name is not null && name.IndexOfAny(Separators) < 0 && TryNormalizeName(name, out _, out _);
    }

    /// <summary>Appends a relative path to this one.</summary>
    /// <param name="relativePath">The path to append.</param>
    /// <returns>The combined path.</returns>
    /// <exception cref="InvalidEntryPathException">The relative path contains an invalid name.</exception>
    public DiskPath Combine(string relativePath) {
        return Parse(Value + Separator + relativePath);
    }

    /// <summary>Checks whether this path is inside another one, at any depth.</summary>
    /// <param name="ancestor">The possible ancestor.</param>
    /// <returns><see langword="true"/> if this path is below <paramref name="ancestor"/>. A path is not below itself.</returns>
    public bool IsDescendantOf(DiskPath ancestor) {
        if (ancestor.IsRoot) {
            return !IsRoot;
        }

        return Value.Length > ancestor.Value.Length && Value[ancestor.Value.Length] == Separator &&
            Value.StartsWith(ancestor.Value, StringComparison.Ordinal);
    }

    /// <summary>Converts text to a path. See <see cref="Parse"/>.</summary>
    /// <param name="path">The text to convert.</param>
    /// <exception cref="InvalidEntryPathException">The text contains an invalid name.</exception>
    [SuppressMessage("Usage", "CA2225", Justification = "Parse is the named alternative.")]
    public static implicit operator DiskPath(string? path) {
        return Parse(path);
    }

    /// <summary>Checks whether two paths are equal.</summary>
    /// <param name="left">The first path.</param>
    /// <param name="right">The second path.</param>
    /// <returns><see langword="true"/> if both paths are the same.</returns>
    public static bool operator ==(DiskPath left, DiskPath right) {
        return left.Equals(right);
    }

    /// <summary>Checks whether two paths are different.</summary>
    /// <param name="left">The first path.</param>
    /// <param name="right">The second path.</param>
    /// <returns><see langword="true"/> if the paths differ.</returns>
    public static bool operator !=(DiskPath left, DiskPath right) {
        return !left.Equals(right);
    }

    /// <summary>Checks whether a path sorts before another.</summary>
    /// <param name="left">The first path.</param>
    /// <param name="right">The second path.</param>
    /// <returns><see langword="true"/> if <paramref name="left"/> sorts first.</returns>
    public static bool operator <(DiskPath left, DiskPath right) {
        return left.CompareTo(right) < 0;
    }

    /// <summary>Checks whether a path sorts after another.</summary>
    /// <param name="left">The first path.</param>
    /// <param name="right">The second path.</param>
    /// <returns><see langword="true"/> if <paramref name="left"/> sorts last.</returns>
    public static bool operator >(DiskPath left, DiskPath right) {
        return left.CompareTo(right) > 0;
    }

    /// <summary>Checks whether a path sorts before another or is the same.</summary>
    /// <param name="left">The first path.</param>
    /// <param name="right">The second path.</param>
    /// <returns><see langword="true"/> if <paramref name="left"/> does not sort last.</returns>
    public static bool operator <=(DiskPath left, DiskPath right) {
        return left.CompareTo(right) <= 0;
    }

    /// <summary>Checks whether a path sorts after another or is the same.</summary>
    /// <param name="left">The first path.</param>
    /// <param name="right">The second path.</param>
    /// <returns><see langword="true"/> if <paramref name="left"/> does not sort first.</returns>
    public static bool operator >=(DiskPath left, DiskPath right) {
        return left.CompareTo(right) >= 0;
    }

    /// <inheritdoc/>
    public bool Equals(DiskPath other) {
        return string.Equals(_value, other._value, StringComparison.Ordinal);
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj) {
        return obj is DiskPath other && Equals(other);
    }

    /// <inheritdoc/>
    public override int GetHashCode() {
        return Value.GetHashCode(StringComparison.Ordinal);
    }

    /// <inheritdoc/>
    public int CompareTo(DiskPath other) {
        return string.CompareOrdinal(Value, other.Value);
    }

    /// <summary>Returns the full path.</summary>
    /// <returns>The same text as <see cref="Value"/>.</returns>
    public override string ToString() {
        return Value;
    }

    /// <summary>Validates a single name and returns its normalised form.</summary>
    internal static string NormalizeName(string name) {
        ArgumentNullException.ThrowIfNull(name);

        if (name.IndexOfAny(Separators) >= 0) {
            throw new InvalidEntryPathException(name, "a name cannot contain path separators");
        }

        return TryNormalizeName(name, out string? normalized, out string? error) ?
            normalized :
            throw new InvalidEntryPathException(name, error);
    }

    /// <summary>Appends a name that is already known to be valid.</summary>
    internal DiskPath Append(string validName) {
        return new DiskPath(_value + Separator + validName);
    }

    private static bool TryParse(string? path, out DiskPath result, [NotNullWhen(false)] out string? error) {
        result = default;
        error = null;
        StringBuilder builder = new();
        int depth = 0;

        foreach (string part in (path ?? "").Split(Separators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)) {
            if (part == ".") {
                continue;
            }

            if (++depth > MaximumDepth) {
                error = $"a path cannot have more than {MaximumDepth} levels";
                return false;
            }

            if (!TryNormalizeName(part, out string? name, out error)) {
                return false;
            }

            builder.Append(Separator).Append(name);
        }

        result = new DiskPath(builder.ToString());
        return true;
    }

    private static bool TryNormalizeName(string name, [NotNullWhen(true)] out string? normalized, [NotNullWhen(false)] out string? error) {
        normalized = null;
        error = null;
        name = name.Trim();

        if (name.Length == 0) {
            error = "a name cannot be empty";
        } else if (name is "." or "..") {
            error = $"'{name}' is not a valid name";
        } else if (name.Any(char.IsControl)) {
            error = "a name cannot contain control characters";
        } else {
            try {
                // macOS reports decomposed names, so the same visible name could otherwise exist twice.
                string composed = name.Normalize(NormalizationForm.FormC);
                if (Encoding.UTF8.GetByteCount(composed) > MaximumNameLength) {
                    error = $"a name cannot be longer than {MaximumNameLength} bytes";
                } else {
                    normalized = composed;
                }
            } catch (ArgumentException) {
                error = "a name must be valid Unicode text";
            }
        }

        return normalized is not null;
    }
}
