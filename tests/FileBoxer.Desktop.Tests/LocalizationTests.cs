using System.Collections;
using System.Globalization;
using System.Resources;
using System.Text.RegularExpressions;
using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Threading;
using FileBoxer.Desktop.Localization;
using FileBoxer.Desktop.Views;

namespace FileBoxer.Desktop.Tests;

public partial class LocalizationTests : DesktopTest {
    private static readonly ResourceManager Resources = new("FileBoxer.Desktop.Localization.Strings", typeof(Localizer).Assembly);

    private static Dictionary<string, string> Load(string language) {
        // The texts in English are the neutral ones.
        CultureInfo culture = language == "en-GB" ? CultureInfo.InvariantCulture : new CultureInfo(language);
        return Resources.GetResourceSet(culture, true, false)!.Cast<DictionaryEntry>()
            .ToDictionary(entry => (string)entry.Key, entry => (string)entry.Value!);
    }

    private static string FindSource() {
        DirectoryInfo? folder = new(TestContext.CurrentContext.TestDirectory);
        while (folder is not null && !Directory.Exists(Path.Combine(folder.FullName, "src", "FileBoxer.Desktop"))) {
            folder = folder.Parent;
        }

        return Path.Combine(folder!.FullName, "src", "FileBoxer.Desktop");
    }

    [Test]
    public void Every_language_has_every_text([Values("pt-PT", "fr-FR", "es-ES")] string language) {
        Dictionary<string, string> english = Load("en-GB");
        Dictionary<string, string> other = Load(language);
        Assert.That(other.Keys, Is.EquivalentTo(english.Keys));
        using (Assert.EnterMultipleScope()) {
            foreach ((string key, string text) in english) {
                Assert.That(other[key], Is.Not.Empty, key);
                Assert.That(Placeholders(other[key]), Is.EquivalentTo(Placeholders(text)), key);
            }
        }
    }

    [Test]
    public void Every_text_in_the_code_exists_and_none_is_left_over() {
        HashSet<string> used = [];
        string code = "";
        foreach (string file in Directory.EnumerateFiles(FindSource(), "*.*", SearchOption.AllDirectories)
                     .Where(file => (file.EndsWith(".cs", StringComparison.Ordinal) || file.EndsWith(".axaml", StringComparison.Ordinal)) &&
                         !file.Contains("/obj/", StringComparison.Ordinal))) {
            string text = File.ReadAllText(file);
            code += text;
            used.UnionWith(UsedKey().Matches(text).Select(match => match.Groups[1].Value));
        }

        Dictionary<string, string> english = Load("en-GB");
        Assert.That(used, Is.Not.Empty);
        Assert.That(used.Except(english.Keys), Is.Empty, "Missing");
        Assert.That(english.Keys.Where(key => !used.Contains(key) && !code.Contains($"\"{key}\"", StringComparison.Ordinal)), Is.Empty, "Unused");
    }

    [Test]
    public void A_menu_has_no_repeated_access_keys([Values("en-GB", "pt-PT", "fr-FR", "es-ES")] string language) {
        Dictionary<string, string> texts = Load(language);
        string[] bar = ["MenuFile", "MenuEdit", "MenuView", "MenuDisk", "MenuTools", "MenuDebug", "MenuWindow", "MenuHelp"];
        char[] keys = [.. bar.Select(key => char.ToLowerInvariant(texts[key][texts[key].IndexOf('_') + 1]))];
        Assert.That(keys, Is.Unique);
    }

    [TestCase("pt-PT", "pt-PT")]
    [TestCase("pt-BR", "pt-PT")]
    [TestCase("fr-CA", "fr-FR")]
    [TestCase("es-MX", "es-ES")]
    [TestCase("en-US", "en-GB")]
    [TestCase("ja-JP", "en-GB")]
    public void The_nearest_language_is_chosen(string wanted, string expected) {
        Assert.That(Localizer.ChooseCulture(wanted).Name, Is.EqualTo(expected));
    }

    [AvaloniaTest]
    public async Task An_open_window_changes_language() {
        await OpenSampleAsync();
        MainWindow window = new(Settings) { DataContext = Main };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Button search = window.FindControl<Avalonia.Controls.StackPanel>("ToolBar")!.Children.OfType<Avalonia.Controls.StackPanel>().Single()
            .Children.OfType<Button>().Last();
        Assert.That(ToolTip.GetTip(search), Is.EqualTo("Search"));
        Settings.Update(current => current with { Language = "fr-FR" });
        Dispatcher.UIThread.RunJobs();
        Assert.That(ToolTip.GetTip(search), Is.EqualTo("Rechercher"));
        Assert.That(Disk.Status, Is.EqualTo("2 fichier(s), 2 dossier(s)"));
        Assert.That(Disk.Entries[^1].SizeText, Is.EqualTo("3,81 Mo"));
    }

    private static string[] Placeholders(string text) {
        return [.. Placeholder().Matches(text).Select(match => match.Value).Distinct().Order()];
    }

    [GeneratedRegex(@"\{\d[^}]*\}")]
    private static partial Regex Placeholder();

    [GeneratedRegex("""(?:\{l:Tr |Localizer\.Get\(")(\w+)""")]
    private static partial Regex UsedKey();
}
