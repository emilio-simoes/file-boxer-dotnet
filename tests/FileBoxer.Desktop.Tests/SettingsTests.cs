using FileBoxer.Desktop.Services;

namespace FileBoxer.Desktop.Tests;

public class SettingsTests {
    private string _folder = "";

    private string FilePath => Path.Combine(_folder, "deep", "settings.json");

    [SetUp]
    public void CreateFolder() {
        _folder = Directory.CreateTempSubdirectory("fileboxer-settings-").FullName;
    }

    [TearDown]
    public void DeleteFolder() {
        Directory.Delete(_folder, true);
    }

    [Test]
    public void Settings_are_remembered() {
        JsonSettingsStore store = new(FilePath);
        store.Update(current => current with { ViewMode = ViewMode.Tiles, Language = "pt-PT", RecentFiles = ["/a"] });
        AppSettings loaded = new JsonSettingsStore(FilePath).Current;
        Assert.That(loaded.ViewMode, Is.EqualTo(ViewMode.Tiles));
        Assert.That(loaded.Language, Is.EqualTo("pt-PT"));
        Assert.That(loaded.RecentFiles, Is.EqualTo(new[] { "/a" }));
    }

    [TestCase("")]
    [TestCase("not json")]
    [TestCase("null")]
    [TestCase("{\"RecentFiles\":null}")]
    [TestCase("{\"ViewMode\":\"Imaginary\"}")]
    public void A_damaged_file_gives_the_defaults(string content) {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, content);
        AppSettings loaded = new JsonSettingsStore(FilePath).Current;
        Assert.That(loaded.ViewMode, Is.EqualTo(ViewMode.Details));
        Assert.That(loaded.RecentFiles, Is.Empty);
    }

    [Test]
    public void Only_the_latest_files_are_remembered() {
        AppSettings settings = new();
        for (int i = 0; i < 12; i++) {
            settings = settings.WithRecentFile($"/{i}");
        }

        settings = settings.WithRecentFile("/5");
        Assert.That(settings.RecentFiles, Has.Count.EqualTo(AppSettings.MaximumRecentFiles));
        Assert.That(settings.RecentFiles[0], Is.EqualTo("/5"));
        Assert.That(settings.RecentFiles, Is.Unique);
    }
}
