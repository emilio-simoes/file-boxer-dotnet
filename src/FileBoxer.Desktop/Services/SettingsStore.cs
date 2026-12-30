using System.Text.Json;
using System.Text.Json.Serialization;

namespace FileBoxer.Desktop.Services;

/// <summary>Keeps the settings and tells when they change.</summary>
internal interface ISettingsStore {
    event EventHandler? Changed;

    AppSettings Current { get; }

    void Update(Func<AppSettings, AppSettings> change);
}

/// <summary>Keeps the settings in a JSON file.</summary>
internal sealed class JsonSettingsStore : ISettingsStore {
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    private readonly string _path;

    public JsonSettingsStore(string path) {
        _path = path;
        Current = Load(path);
    }

    public event EventHandler? Changed;

    public AppSettings Current { get; private set; }

    public void Update(Func<AppSettings, AppSettings> change) {
        Current = change(Current);
        try {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            string temporary = _path + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(Current, Options));
            File.Move(temporary, _path, true);
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
            // The settings still work until the application is closed.
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    private static AppSettings Load(string path) {
        try {
            AppSettings? settings = File.Exists(path) ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), Options) : null;
            // A file edited by hand can have nulls where they are not allowed.
            return settings is { RecentFiles: not null, LogFolder: not null } ? settings : new AppSettings();
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) {
            return new AppSettings();
        }
    }
}
