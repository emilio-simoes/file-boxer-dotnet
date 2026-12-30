using System.Buffers;
using System.Globalization;

namespace FileBoxer;

/// <summary>Converts between numbers of bytes and text such as <c>1.5 GB</c>. Each unit is 1024 times the previous one.</summary>
public static class ByteSize {
    private const int UnitFactor = 1024;

    private static readonly SearchValues<char> NumberCharacters = SearchValues.Create("0123456789.");
    private static readonly string[] DefaultUnits = ["B", "KB", "MB", "GB", "TB", "PB", "EB"];

    /// <summary>Formats a number of bytes with the most convenient unit.</summary>
    /// <param name="bytes">The number of bytes.</param>
    /// <param name="provider">The culture for the number.</param>
    /// <param name="units">
    /// The seven unit symbols, from bytes to exabytes, or <see langword="null"/> for the English ones.
    /// </param>
    /// <returns>The text, with up to two decimal places.</returns>
    public static string Format(long bytes, IFormatProvider provider, IReadOnlyList<string>? units = null) {
        units ??= DefaultUnits;
        double value = bytes;
        int unit = 0;
        // Values that would be rounded to 1024 go to the next unit too.
        while (Math.Abs(value) >= UnitFactor - 0.005 && unit < DefaultUnits.Length - 1) {
            value /= UnitFactor;
            unit++;
        }

        return $"{value.ToString("0.##", provider)} {units[unit]}";
    }

    /// <summary>Reads a size such as <c>4096</c>, <c>700MB</c>, <c>1.5 GB</c> or <c>2GiB</c>.</summary>
    /// <param name="text">The text to read. The decimal separator is a dot, and upper and lower case are the same.</param>
    /// <param name="bytes">The number of bytes.</param>
    /// <returns><see langword="true"/> if the text is valid.</returns>
    public static bool TryParse(string? text, out long bytes) {
        bytes = 0;
        if (string.IsNullOrWhiteSpace(text)) {
            return false;
        }

        text = text.Trim();
        int length = text.AsSpan().IndexOfAnyExcept(NumberCharacters);
        string number = length < 0 ? text : text[..length];
        string symbol = length < 0 ? "" : text[length..].Trim().ToUpperInvariant();
        if (symbol.Length == 3 && symbol[1] == 'I') {
            symbol = symbol.Remove(1, 1);
        } else if (symbol.Length == 1 && symbol != "B") {
            symbol += "B";
        }

        int unit = symbol.Length == 0 ? 0 : Array.IndexOf(DefaultUnits, symbol);
        if (unit < 0 || !decimal.TryParse(number, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal value)) {
            return false;
        }

        for (; unit > 0; unit--) {
            if (value > long.MaxValue) {
                return false;
            }

            value *= UnitFactor;
        }

        if (value > long.MaxValue) {
            return false;
        }

        bytes = (long)value;
        return true;
    }
}
