namespace FileBoxer.Tests;

public class DiskPathTests {
    [TestCase(null, "/")]
    [TestCase("", "/")]
    [TestCase("/", "/")]
    [TestCase("///", "/")]
    [TestCase("hello", "/hello")]
    [TestCase("/there", "/there")]
    [TestCase("/path/to/directory/", "/path/to/directory")]
    [TestCase("path/to/file.txt", "/path/to/file.txt")]
    [TestCase("./path/./file", "/path/file")]
    [TestCase("\\other\\guys\\separators", "/other/guys/separators")]
    [TestCase("/to//much///separators", "/to/much/separators")]
    [TestCase("/with/  discard-able   /  spaces   ", "/with/discard-able/spaces")]
    [TestCase("/a b/$ROOT$", "/a b/$ROOT$")]
    public void Parse_normalises_the_path(string? source, string expected) {
        Assert.That(DiskPath.Parse(source).Value, Is.EqualTo(expected));
    }

    [TestCase("..")]
    [TestCase("/a/../b")]
    [TestCase("/a/b\0c")]
    [TestCase("/a\nb")]
    public void Parse_rejects_invalid_paths(string source) {
        Assert.That(() => DiskPath.Parse(source), Throws.TypeOf<InvalidEntryPathException>());
        Assert.That(DiskPath.TryParse(source, out DiskPath path), Is.False);
        Assert.That(path.IsRoot);
    }

    [Test]
    public void Names_must_be_valid_unicode() {
        Assert.That(DiskPath.IsValidName("a\ud800"), Is.False);
    }

    [Test]
    public void Names_are_limited_by_their_size_in_bytes() {
        Assert.That(DiskPath.IsValidName(new string('a', 255)));
        Assert.That(DiskPath.IsValidName(new string('a', 256)), Is.False);
        Assert.That(DiskPath.IsValidName(new string('ç', 128)), Is.False);
    }

    [TestCase("a/b")]
    [TestCase("a\\b")]
    [TestCase("")]
    [TestCase("  ")]
    [TestCase(null)]
    public void Names_cannot_be_empty_or_contain_separators(string? name) {
        Assert.That(DiskPath.IsValidName(name), Is.False);
    }

    [Test]
    public void Paths_have_a_maximum_depth() {
        string path = string.Join('/', Enumerable.Repeat("a", DiskPath.MaximumDepth));
        Assert.That(DiskPath.TryParse(path, out _));
        Assert.That(DiskPath.TryParse(path + "/a", out _), Is.False);
    }

    [Test]
    public void Decomposed_and_composed_names_are_the_same() {
        Assert.That(DiskPath.Parse("/cafe\u0301"), Is.EqualTo(DiskPath.Parse("/caf\u00e9")));
    }

    [Test]
    public void Parts_of_a_path_are_available() {
        DiskPath path = "/photos/2024/beach.jpg";
        Assert.That(path.Name, Is.EqualTo("beach.jpg"));
        Assert.That(path.Parent.Value, Is.EqualTo("/photos/2024"));
        Assert.That(path.Segments, Is.EqualTo(new[] { "photos", "2024", "beach.jpg" }));
        Assert.That(DiskPath.Parse("/photos").Parent, Is.EqualTo(DiskPath.Root));
        Assert.That(DiskPath.Root.Parent, Is.EqualTo(DiskPath.Root));
        Assert.That(DiskPath.Root.Name, Is.Empty);
        Assert.That(DiskPath.Root.Segments, Is.Empty);
    }

    [Test]
    public void Combine_appends_relative_paths() {
        Assert.That(DiskPath.Root.Combine("a").Combine("/b/c").Value, Is.EqualTo("/a/b/c"));
    }

    [TestCase("/a/b", "/a", true)]
    [TestCase("/a/b", "/", true)]
    [TestCase("/a", "/a", false)]
    [TestCase("/foobar", "/foo", false)]
    [TestCase("/", "/", false)]
    public void IsDescendantOf_compares_whole_segments(string path, string ancestor, bool expected) {
        Assert.That(DiskPath.Parse(path).IsDescendantOf(ancestor), Is.EqualTo(expected));
    }

    [Test]
    public void Paths_are_case_sensitive_and_ordered() {
        DiskPath upper = "/A";
        DiskPath lower = "/a";
        Assert.That(upper != lower);
        Assert.That(upper < lower && upper <= lower && lower > upper && lower >= upper);
        Assert.That(new HashSet<DiskPath> { upper, lower, "/A" }, Has.Count.EqualTo(2));
    }
}
