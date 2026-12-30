using System.Globalization;
using Avalonia.Data.Converters;

namespace FileBoxer.Desktop.Views;

/// <summary>Converts whether something is hidden to its opacity.</summary>
internal sealed class DimmedConverter : IValueConverter {
    public static DimmedConverter Instance { get; } = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) {
        return value is true ? 0.5 : 1.0;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) {
        throw new NotSupportedException();
    }
}
