using System.Globalization;

namespace FileBoxer.Desktop.Services;

/// <summary>Saves text files with the date in the name.</summary>
internal static class TextReport {
    public static string Save(string folder, string prefix, TimeProvider timeProvider, string content) {
        Directory.CreateDirectory(folder);
        string name = $"{prefix}-{timeProvider.GetLocalNow().ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}";
        string path = Path.Combine(folder, name + ".txt");
        for (int i = 2; File.Exists(path); i++) {
            path = Path.Combine(folder, $"{name}-{i}.txt");
        }

        File.WriteAllText(path, content);
        return path;
    }
}
