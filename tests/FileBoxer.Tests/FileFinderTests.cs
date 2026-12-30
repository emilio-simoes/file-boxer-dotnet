using System.Text.RegularExpressions;
using FileBoxer.FileSystem;
using FileBoxer.Search;

namespace FileBoxer.Tests;

public class FileFinderTests : DiskTest {
    private VirtualDisk _disk = null!;

    [SetUp]
    public void SetUp() {
        _disk = CreateDisk();
        _disk.Files.WriteAllBytes("/photos/2023/beach.JPG", new byte[3000]);
        _disk.Files.WriteAllBytes("/photos/2024/beach.jpg", new byte[2000]);
        _disk.Files.WriteAllBytes("/photos/2024/raw/beach.raw", new byte[9000]);
        _disk.Files.WriteAllBytes("/photos/cover.png", new byte[100]);
        _disk.Files.WriteAllBytes("/notes (1).txt", []);
        _disk.Files.WriteAllBytes("/hidden/secret.jpg", new byte[10]);
        _disk.Files.SetAttributes("/hidden", EntryAttributes.Hidden);
    }

    [TearDown]
    public void TearDown() {
        _disk.Dispose();
    }

    private IEnumerable<string> Find(SearchQuery query) {
        return Paths(_disk.Finder.Find(query));
    }

    [TestCase("*.jpg", "/photos/2023/beach.JPG /photos/2024/beach.jpg")]
    [TestCase("*.png;*.raw", "/photos/2024/raw/beach.raw /photos/cover.png")]
    [TestCase("beach.???", "/photos/2023/beach.JPG /photos/2024/beach.jpg /photos/2024/raw/beach.raw")]
    [TestCase("202?", "/photos/2023 /photos/2024")]
    [TestCase("beach", "")]
    [TestCase("b*c*.r*w", "/photos/2024/raw/beach.raw")]
    [TestCase("photos/*/beach.*", "/photos/2023/beach.JPG /photos/2024/beach.jpg")]
    [TestCase("photos/**/beach.*", "/photos/2023/beach.JPG /photos/2024/beach.jpg /photos/2024/raw/beach.raw")]
    [TestCase("**/raw/**", "/photos/2024/raw /photos/2024/raw/beach.raw")]
    [TestCase("/photos", "/photos")]
    public void Wildcards(string pattern, string expected) {
        Assert.That(Find(new SearchQuery(pattern)), Is.EqualTo(expected.Split(' ', StringSplitOptions.RemoveEmptyEntries)));
    }

    [Test]
    public void Special_characters_in_wildcards_have_no_other_meaning() {
        // Parentheses have a special meaning in regular expressions, but not in wildcards.
        Assert.That(Find(new SearchQuery("notes (1).*")), Is.EqualTo(new[] { "/notes (1).txt" }));
        Assert.That(Find(new SearchQuery("notes .1..*")), Is.Empty);
    }

    [Test]
    public void Question_marks_match_whole_characters() {
        _disk.Files.WriteAllText("/😀.txt", "");
        Assert.That(Find(new SearchQuery("?.txt")), Is.EqualTo(new[] { "/😀.txt" }));
    }

    [TestCase(PatternType.Contains, "EAC", true, 3)]
    [TestCase(PatternType.Contains, "EAC", false, 0)]
    [TestCase(PatternType.Exact, "BEACH.jpg", true, 2)]
    [TestCase(PatternType.Exact, "beach.jpg", false, 1)]
    [TestCase(PatternType.Wildcard, "*.jpg", false, 1)]
    [TestCase(PatternType.Regex, "^be.*(jpg|raw)$", true, 3)]
    [TestCase(PatternType.Regex, "^be.*(jpg|raw)$", false, 2)]
    [TestCase(PatternType.Regex, "(?<=ea)ch", true, 3)]
    public void Pattern_types_and_case(PatternType type, string pattern, bool ignoreCase, int expected) {
        Assert.That(Find(new SearchQuery(pattern) { PatternType = type, IgnoreCase = ignoreCase }).Count(), Is.EqualTo(expected));
    }

    [Test]
    public void Invalid_expressions_are_reported() {
        Assert.That(() => Find(new SearchQuery("(") { PatternType = PatternType.Regex }), Throws.InstanceOf<RegexParseException>());
        Assert.That(() => Find(new SearchQuery("")), Throws.InstanceOf<ArgumentException>());
        Assert.That(() => Find(new SearchQuery { Directory = "/missing" }), Throws.TypeOf<EntryNotFoundException>());
    }

    [Test, CancelAfter(5000)]
    public void Hostile_patterns_do_not_hang() {
        _disk.Files.WriteAllText("/" + new string('a', 200), "");
        Assert.That(Find(new SearchQuery(string.Concat(Enumerable.Repeat("*a", 60)) + "b")), Is.Empty);
        Assert.That(Find(new SearchQuery("^(a+)+b$") { PatternType = PatternType.Regex }), Is.Empty);
    }

    [Test]
    public void The_search_can_be_limited() {
        Assert.That(Find(new SearchQuery { Directory = "/photos", Recursive = false }),
            Is.EqualTo(new[] { "/photos/2023", "/photos/2024", "/photos/cover.png" }));
        Assert.That(Find(new SearchQuery("beach*") { Directory = "/photos/2024" }).Count(), Is.EqualTo(2));
        Assert.That(Find(new SearchQuery { MaximumResults = 2 }).Count(), Is.EqualTo(2));
        Assert.That(Find(new SearchQuery { Kind = EntryKind.Directory }).Count(), Is.EqualTo(4));
        Assert.That(Find(new SearchQuery("*.jpg") { IncludeHidden = true }).Count(), Is.EqualTo(3));
    }

    [Test]
    public void Size_filters() {
        Assert.That(Count(SizeFilter.Exactly(0)), Is.EqualTo(1));
        Assert.That(Count(SizeFilter.AtLeast(3000)), Is.EqualTo(2));
        Assert.That(Count(SizeFilter.AtMost(100)), Is.EqualTo(2));
        Assert.That(Count(SizeFilter.Between(100, 3000)), Is.EqualTo(3));
        Assert.That(Count(SizeFilter.AtLeast(100), SizeFilter.AtMost(100)), Is.EqualTo(1));
        Assert.That(() => SizeFilter.Between(2, 1), Throws.InstanceOf<ArgumentException>());
    }

    [Test]
    public void Date_filters() {
        DateTimeOffset local = new(new DateTime(2020, 2, 29, 23, 59, 0, DateTimeKind.Local));
        _disk.Files.SetDates("/photos/cover.png", local, local.AddDays(10));
        DateOnly day = new(2020, 2, 29);
        Assert.That(Count(DateFilter.On(DateField.Created, day)), Is.EqualTo(1));
        Assert.That(Count(DateFilter.On(DateField.Modified, day)), Is.Zero);
        Assert.That(Count(DateFilter.Until(DateField.Modified, day.AddDays(10))), Is.EqualTo(1));
        Assert.That(Count(DateFilter.Between(DateField.Created, day.AddDays(-1), day)), Is.EqualTo(1));
        Assert.That(Count(DateFilter.Since(DateField.Accessed, day)), Is.GreaterThan(1));
        Assert.That(() => DateFilter.Between(DateField.Created, day, day.AddDays(-1)), Throws.InstanceOf<ArgumentException>());
    }

    [Test]
    public void Attribute_and_custom_filters() {
        _disk.Files.SetAttributes("/photos/cover.png", EntryAttributes.ReadOnly);
        Assert.That(Count(new AttributesFilter(EntryAttributes.ReadOnly)), Is.EqualTo(1));
        Assert.That(Count(new OwnerFilter("me")), Is.GreaterThan(1));
        Assert.That(Count(new OwnerFilter("someone else")), Is.Zero);
    }

    [Test]
    public void A_search_can_be_cancelled() {
        Assert.That(() => _disk.Finder.Find(new SearchQuery(), new CancellationToken(true)), Throws.InstanceOf<OperationCanceledException>());
    }

    private int Count(params IEntryFilter[] filters) {
        return _disk.Finder.Find(new SearchQuery { Filters = filters }).Count;
    }

    private sealed class OwnerFilter(string owner) : IEntryFilter {
        public bool Matches(VirtualEntry entry) {
            return entry.Owner == owner;
        }
    }
}
