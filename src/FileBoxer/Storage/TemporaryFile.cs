namespace FileBoxer.Storage;

/// <summary>Helps to replace files safely: write a temporary file next to the final one, then rename it.</summary>
internal static class TemporaryFile {
    public static string GetPathFor(string path) {
        return $"{path}.{Path.GetRandomFileName()}.tmp";
    }

    public static void TryDelete(string path) {
        try {
            File.Delete(path);
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
            // The original error is more useful than this one.
        }
    }

    public static void CopyPermissions(string source, string destination) {
        if (!OperatingSystem.IsWindows()) {
            File.SetUnixFileMode(destination, File.GetUnixFileMode(source));
        }
    }
}
