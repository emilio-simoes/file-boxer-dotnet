using System.ComponentModel;
using System.Globalization;
using System.Resources;

namespace FileBoxer.Desktop.Localization;

/// <summary>Provides the texts of the application in the current language, which can change at any time.</summary>
internal sealed class Localizer {
    // It must be read before anything changes it.
    private static readonly CultureInfo SystemCulture = CultureInfo.CurrentUICulture;

    private readonly ResourceManager _resources = new("FileBoxer.Desktop.Localization.Strings", typeof(Localizer).Assembly);
    private readonly Dictionary<string, LocalizedText> _texts = [];

    private Localizer() {
        Culture = ChooseCulture(null);
    }

    /// <summary>Occurs after the language changes.</summary>
    public event EventHandler? LanguageChanged;

    /// <summary>Gets the available languages. The first one is used when there is nothing better.</summary>
    public static IReadOnlyList<CultureInfo> Languages { get; } =
        [new CultureInfo("en-GB"), new CultureInfo("pt-PT"), new CultureInfo("fr-FR"), new CultureInfo("es-ES")];

    /// <summary>Gets the only instance. Texts are needed everywhere, and the user has a single language.</summary>
    public static Localizer Instance { get; } = new();

    /// <summary>Gets the current language, which is also used to format dates and numbers.</summary>
    public CultureInfo Culture { get; private set; }

    /// <summary>Gets a text in the current language.</summary>
    public static string Get(string key) {
        return Instance.Find(key, Instance.Culture) ?? key;
    }

    /// <summary>Gets a text in the current language and fills in its values.</summary>
    public static string Get(string key, params object?[] values) {
        return string.Format(Instance.Culture, Get(key), values);
    }

    /// <summary>Changes the language.</summary>
    /// <param name="name">The name of the language, or null for the one that best matches the system.</param>
    public void SetLanguage(string? name) {
        CultureInfo culture = ChooseCulture(name);
        CultureInfo.CurrentUICulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        if (culture.Equals(Culture)) {
            return;
        }

        Culture = culture;
        foreach (LocalizedText text in _texts.Values) {
            text.Refresh();
        }

        LanguageChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Gets a text that notifies when it changes, for bindings.</summary>
    public LocalizedText GetText(string key) {
        if (!_texts.TryGetValue(key, out LocalizedText? text)) {
            text = new LocalizedText(key);
            _texts.Add(key, text);
        }

        return text;
    }

    internal static CultureInfo ChooseCulture(string? name) {
        CultureInfo wanted = name is null ? SystemCulture : new CultureInfo(name);
        return Languages.FirstOrDefault(language => language.Name == wanted.Name) ??
            Languages.FirstOrDefault(language => language.TwoLetterISOLanguageName == wanted.TwoLetterISOLanguageName) ??
            Languages[0];
    }

    private string? Find(string key, CultureInfo culture) {
        return _resources.GetString(key, culture);
    }
}

/// <summary>A text that follows the current language.</summary>
internal sealed class LocalizedText(string key) : INotifyPropertyChanged {
    public event PropertyChangedEventHandler? PropertyChanged;

    public string Value => Localizer.Get(key);

    internal void Refresh() {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
    }
}
