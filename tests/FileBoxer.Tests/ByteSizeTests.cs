using System.Globalization;

namespace FileBoxer.Tests;

public class ByteSizeTests {
    [TestCase(0, "0 B")]
    [TestCase(1023, "1023 B")]
    [TestCase(1024, "1 KB")]
    [TestCase(1536, "1.5 KB")]
    [TestCase(1024 * 1024 - 1, "1 MB")]
    [TestCase(2147483648, "2 GB")]
    [TestCase(long.MaxValue, "8 EB")]
    public void Formats_with_the_best_unit(long bytes, string expected) {
        Assert.That(ByteSize.Format(bytes, CultureInfo.InvariantCulture), Is.EqualTo(expected));
    }

    [Test]
    public void Formats_for_other_cultures() {
        Assert.That(ByteSize.Format(1536, CultureInfo.GetCultureInfo("fr-FR"), ["o", "Ko", "Mo", "Go", "To", "Po", "Eo"]), Is.EqualTo("1,5 Ko"));
    }

    [TestCase("0", 0)]
    [TestCase("4096", 4096)]
    [TestCase("10 b", 10)]
    [TestCase("1k", 1024)]
    [TestCase("1.5 MB", 1572864)]
    [TestCase("2GiB", 2147483648)]
    public void Parses_sizes(string text, long expected) {
        Assert.That(ByteSize.TryParse(text, out long bytes));
        Assert.That(bytes, Is.EqualTo(expected));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("MB")]
    [TestCase("-1")]
    [TestCase("1.2.3")]
    [TestCase("5 apples")]
    [TestCase("100000 EB")]
    [TestCase("99999999999999999999999999999999999999")]
    public void Rejects_invalid_sizes(string? text) {
        Assert.That(ByteSize.TryParse(text, out _), Is.False);
    }
}
