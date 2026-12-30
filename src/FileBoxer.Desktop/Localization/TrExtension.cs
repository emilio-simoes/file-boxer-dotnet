using Avalonia.Data;
using Avalonia.Markup.Xaml;

namespace FileBoxer.Desktop.Localization;

/// <summary>Shows a localised text in XAML, as in <c>Text="{l:Tr Cancel}"</c>. It changes with the language.</summary>
internal sealed class TrExtension(string key) : MarkupExtension {
    public override object ProvideValue(IServiceProvider serviceProvider) {
        LocalizedText text = Localizer.Instance.GetText(key);
        return CompiledBinding.Create<LocalizedText, string>(source => source.Value, text);
    }
}
