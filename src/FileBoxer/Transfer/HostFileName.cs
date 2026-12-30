namespace FileBoxer.Transfer;

/// <summary>Converts entry names to names that the host file system accepts.</summary>
internal static class HostFileName {
    private static readonly HashSet<char> InvalidCharacters = [.. Path.GetInvalidFileNameChars()];

    /// <summary>
    /// Replaces the characters that are not allowed. On Windows this also prevents a name such as <c>file:stream</c> from being
    /// read as something other than a file name.
    /// </summary>
    public static string FromEntryName(string name) {
        string result = string.Concat(name.Select(character => InvalidCharacters.Contains(character) ? '_' : character));
        return OperatingSystem.IsWindows() ? result.TrimEnd('.', ' ') is { Length: > 0 } trimmed ? trimmed : "_" : result;
    }
}
