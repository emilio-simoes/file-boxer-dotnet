using System.Collections.ObjectModel;
using System.Globalization;

namespace FileBoxer.Desktop.Services;

/// <summary>Records what the application does. It is only shown in debug mode.</summary>
internal sealed class ActivityLog(TimeProvider timeProvider) {
    private const int MaximumEntries = 5000;

    public ObservableCollection<string> Entries { get; } = [];

    public void Add(string message) {
        if (Entries.Count == MaximumEntries) {
            Entries.RemoveAt(0);
        }

        Entries.Add($"{timeProvider.GetLocalNow().ToString("HH:mm:ss", CultureInfo.InvariantCulture)}  {message}");
    }

    public void Add(Exception exception) {
        Add(exception.ToString());
    }

    public void Clear() {
        Entries.Clear();
    }

    /// <summary>Saves the entries in a new file and returns its path.</summary>
    public string Save(string folder) {
        return TextReport.Save(folder, "log", timeProvider, string.Join(Environment.NewLine, Entries));
    }
}
