using FileBoxer.FileSystem;

namespace FileBoxer.Tests;

public class FileSystemTests : DiskTest {
    private VirtualDisk _disk = null!;

    private IVirtualFileSystem Files => _disk.Files;

    [SetUp]
    public void SetUp() {
        _disk = CreateDisk();
    }

    [TearDown]
    public void TearDown() {
        _disk.Dispose();
    }

    private void Reopen() {
        _disk.Dispose();
        _disk = OpenDisk();
    }

    [Test]
    public void Directories_are_created_with_their_parents() {
        DirectoryEntry directory = Files.CreateDirectory("/a/b/c");
        Assert.That(directory.Path.Value, Is.EqualTo("/a/b/c"));
        Assert.That(directory.Name, Is.EqualTo("c"));
        Assert.That(directory.IsEmpty);
        Assert.That(directory.Owner, Is.EqualTo("me"));
        Reopen();
        Assert.That(Files.DirectoryExists("/a/b/c"));
        Assert.That(Files.FileExists("/a/b/c"), Is.False);
        Assert.That(Files.GetDirectory("/a").DirectoryCount, Is.EqualTo(1));
    }

    [Test]
    public void Creating_an_existing_directory_changes_nothing() {
        Files.CreateDirectory("/a");
        Clock.Now += TimeSpan.FromDays(1);
        Assert.That(Files.CreateDirectory("/a").CreatedOn, Is.LessThan(Clock.Now));
    }

    [Test]
    public void Files_and_directories_cannot_share_a_path() {
        Files.WriteAllText("/file", "");
        Files.CreateDirectory("/directory");
        Assert.That(() => Files.CreateDirectory("/file"), Throws.TypeOf<EntryAlreadyExistsException>());
        Assert.That(() => Files.CreateDirectory("/file/child"), Throws.TypeOf<EntryAlreadyExistsException>());
        Assert.That(() => Files.WriteAllText("/directory", "", true), Throws.TypeOf<EntryAlreadyExistsException>());
        Assert.That(() => Files.WriteAllText("/file/child", ""), Throws.TypeOf<EntryAlreadyExistsException>());
        Assert.That(() => Files.WriteAllText("/", "", true), Throws.TypeOf<EntryAlreadyExistsException>());
    }

    [Test]
    public void Names_differ_by_case() {
        Files.WriteAllText("/File", "upper");
        Files.WriteAllText("/file", "lower");
        Assert.That(Files.ReadAllText("/File"), Is.EqualTo("upper"));
        Assert.That(Files.ReadAllText("/file"), Is.EqualTo("lower"));
    }

    [Test]
    public void The_same_name_can_be_nested() {
        Files.WriteAllText("/a/a/a", "deep");
        Files.CreateDirectory("/b/a");
        Reopen();
        Assert.That(Files.ReadAllText("/a/a/a"), Is.EqualTo("deep"));
        Assert.That(Files.Exists("/b/a/a"), Is.False);
    }

    [Test]
    public void Missing_entries_are_reported() {
        Files.WriteAllText("/file", "");
        Assert.That(() => Files.GetEntry("/missing"), Throws.TypeOf<EntryNotFoundException>().With.Property("Path").EqualTo((DiskPath)"/missing"));
        Assert.That(() => Files.GetFile("/"), Throws.TypeOf<EntryNotFoundException>());
        Assert.That(() => Files.GetDirectory("/file"), Throws.TypeOf<EntryNotFoundException>());
        Assert.That(() => Files.List("/file"), Throws.TypeOf<EntryNotFoundException>());
        Assert.That(() => Files.OpenRead("/file/child"), Throws.TypeOf<EntryNotFoundException>());
        Assert.That(() => Files.Rename("/missing", "x"), Throws.TypeOf<EntryNotFoundException>());
        Assert.That(() => Files.Copy("/missing", "/x"), Throws.TypeOf<EntryNotFoundException>());
        Assert.That(() => Files.Copy("/file", "/missing/x"), Throws.TypeOf<EntryNotFoundException>());
    }

    [Test]
    public void Listings_are_sorted_and_leave_out_hidden_entries() {
        foreach (string name in new[] { "b.txt", "C.txt", "a.txt", "secret" }) {
            Files.WriteAllText(name, "");
        }

        Files.CreateDirectory("/z");
        Files.SetAttributes("/secret", EntryAttributes.Hidden);
        Assert.That(Paths(Files.List("/")), Is.EqualTo(new[] { "/z", "/a.txt", "/b.txt", "/C.txt" }));
        Assert.That(Paths(Files.List("/", true)), Is.EqualTo(new[] { "/z", "/a.txt", "/b.txt", "/C.txt", "/secret" }));
        Assert.That(Files.Exists("/secret"));
    }

    [Test]
    public void Overwriting_keeps_the_creation_date_and_attributes() {
        FileEntry original = Files.WriteAllText("/a", "one");
        Files.SetAttributes("/a", EntryAttributes.Hidden);
        Clock.Now += TimeSpan.FromHours(1);
        Assert.That(() => Files.WriteAllText("/a", "two"), Throws.TypeOf<EntryAlreadyExistsException>());
        FileEntry updated = Files.WriteAllText("/a", "two", true);
        Assert.That(updated.CreatedOn, Is.EqualTo(original.CreatedOn));
        Assert.That(updated.ModifiedOn, Is.EqualTo(Clock.Now));
        Assert.That(updated.IsHidden);
        Assert.That(Files.ReadAllText("/a"), Is.EqualTo("two"));
    }

    [Test]
    public void Changing_the_contents_of_a_directory_changes_its_date() {
        Files.CreateDirectory("/a");
        Clock.Now += TimeSpan.FromHours(1);
        Files.WriteAllText("/a/b", "");
        Assert.That(Files.GetEntry("/a").ModifiedOn, Is.EqualTo(Clock.Now));
        Clock.Now += TimeSpan.FromHours(1);
        Files.Delete("/a/b");
        Assert.That(Files.GetEntry("/a").ModifiedOn, Is.EqualTo(Clock.Now));
    }

    [Test]
    public void Deleting_a_directory_with_contents_must_be_recursive() {
        Files.WriteAllText("/a/b/c", "");
        Assert.That(() => Files.Delete("/a"), Throws.TypeOf<InvalidDiskOperationException>());
        Assert.That(() => Files.Delete("/", true), Throws.TypeOf<InvalidDiskOperationException>());
        Files.Delete("/a", true);
        Reopen();
        Assert.That(Files.List("/"), Is.Empty);
    }

    [Test]
    public void Read_only_entries_are_protected() {
        Files.WriteAllText("/a/b", "original");
        Files.WriteAllText("/c", "other");
        Files.SetAttributes("/a/b", EntryAttributes.ReadOnly);
        Assert.That(() => Files.Delete("/a", true), Throws.TypeOf<ReadOnlyEntryException>().With.Property("Path").EqualTo((DiskPath)"/a/b"));
        Assert.That(() => Files.WriteAllText("/a/b", "new", true), Throws.TypeOf<ReadOnlyEntryException>());
        Assert.That(() => Files.Copy("/c", "/a/b", true), Throws.TypeOf<ReadOnlyEntryException>());
        Assert.That(() => _disk.RecycleBin.Recycle("/a"), Throws.TypeOf<ReadOnlyEntryException>());
        Assert.That(Files.ReadAllText("/a/b"), Is.EqualTo("original"));
        Files.Delete("/a", true, true);
        Assert.That(Files.Exists("/a"), Is.False);
    }

    [Test]
    public void Attributes_and_dates_can_be_changed() {
        Files.WriteAllText("/a", "");
        DateTimeOffset date = new(1999, 12, 31, 23, 0, 0, TimeSpan.FromHours(1));
        Files.SetAttributes("/a", EntryAttributes.Hidden | EntryAttributes.ReadOnly);
        Files.SetDates("/a", date, date.AddDays(1));
        Reopen();
        VirtualEntry entry = Files.GetEntry("/a");
        Assert.That(entry.IsHidden && entry.IsReadOnly);
        Assert.That(entry.CreatedOn, Is.EqualTo(date));
        Assert.That(entry.ModifiedOn, Is.EqualTo(date.AddDays(1)));
        Assert.That(() => Files.SetAttributes("/", EntryAttributes.Hidden), Throws.TypeOf<InvalidDiskOperationException>());
        Assert.That(() => Files.SetAttributes("/a", (EntryAttributes)64), Throws.InstanceOf<ArgumentException>());
    }

    [Test]
    public void Entries_can_be_renamed() {
        Files.WriteAllText("/a/b", "text");
        Assert.That(Files.Rename("/a", "x").Path.Value, Is.EqualTo("/x"));
        Assert.That(Files.Rename("/x/b", "$weird$ name").Name, Is.EqualTo("$weird$ name"));
        Assert.That(Files.Rename("/x", "x").Path.Value, Is.EqualTo("/x"));
        Reopen();
        Assert.That(Files.ReadAllText("/x/$weird$ name"), Is.EqualTo("text"));
        Files.CreateDirectory("/y");
        Assert.That(() => Files.Rename("/y", "x"), Throws.TypeOf<EntryAlreadyExistsException>());
        Assert.That(() => Files.Rename("/y", "a/b"), Throws.TypeOf<InvalidEntryPathException>());
        Assert.That(() => Files.Rename("/", "x"), Throws.TypeOf<InvalidDiskOperationException>());
    }

    [Test]
    public void Copies_share_storage_until_they_change() {
        byte[] content = RandomBytes(1_000_000);
        Files.WriteAllBytes("/a/file", content);
        long used = _disk.Info.UsedSpace;
        Files.Copy("/a", "/b");
        Assert.That(_disk.Info.UsedSpace, Is.LessThanOrEqualTo(used + 4096));
        Assert.That(Files.GetStatistics("/"), Is.EqualTo(new DirectoryStatistics(2, 2, 2_000_000, Files.GetFile("/a/file").SizeOnDisk)));
        Files.WriteAllText("/a/file", "changed", true);
        Reopen();
        Assert.That(Files.ReadAllBytes("/b/file"), Is.EqualTo(content));
        Files.Delete("/b", true);
        Assert.That(_disk.Info.UsedSpace, Is.LessThan(100_000));
        AssertHealthy(_disk);
    }

    [Test]
    public void Directories_with_similar_names_are_independent() {
        // "/foobar" starts with "/foo", but it is not inside it.
        Files.WriteAllText("/foo/file", "text");
        Files.Copy("/foo", "/foobar");
        Files.Move("/foobar", "/foobarbaz");
        Assert.That(Files.ReadAllText("/foobarbaz/file"), Is.EqualTo("text"));
        Assert.That(Files.Exists("/foobar"), Is.False);
    }

    [TestCase("/a", "/a")]
    [TestCase("/a", "/a/b/c")]
    [TestCase("/a/b", "/a")]
    [TestCase("/", "/a/x")]
    public void Entries_cannot_be_moved_or_copied_into_themselves(string source, string destination) {
        Files.CreateDirectory("/a/b");
        Assert.That(() => Files.Move(source, destination, true), Throws.TypeOf<InvalidDiskOperationException>());
        Assert.That(() => Files.Copy(source, destination, true), Throws.TypeOf<InvalidDiskOperationException>());
        Assert.That(Files.DirectoryExists("/a/b"));
    }

    [Test]
    public void Moving_can_change_the_name() {
        Files.WriteAllText("/a/b", "text");
        Files.CreateDirectory("/c");
        Assert.That(Files.Move("/a/b", "/c/d").Path.Value, Is.EqualTo("/c/d"));
        Reopen();
        Assert.That(Files.ReadAllText("/c/d"), Is.EqualTo("text"));
        Assert.That(Files.GetDirectory("/a").IsEmpty);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void Directories_can_be_merged(bool moving) {
        Files.WriteAllText("/a/sub/same", "new");
        Files.WriteAllText("/a/sub/added", "added");
        Files.WriteAllText("/b/sub/same", "old");
        Files.WriteAllText("/b/sub/kept", "kept");
        Assert.That(() => Relocate("/a", "/b", false), Throws.TypeOf<EntryAlreadyExistsException>());
        Relocate("/a", "/b", true);
        Reopen();
        Assert.That(Paths(Files.List("/b/sub")), Is.EqualTo(new[] { "/b/sub/added", "/b/sub/kept", "/b/sub/same" }));
        Assert.That(Files.ReadAllText("/b/sub/same"), Is.EqualTo("new"));
        Assert.That(Files.Exists("/a/sub/same"), Is.EqualTo(!moving));
        return;

        void Relocate(string source, string destination, bool overwrite) {
            _ = moving ? Files.Move(source, destination, overwrite) : Files.Copy(source, destination, overwrite);
        }
    }

    [Test]
    public void A_merge_with_conflicts_changes_nothing() {
        Files.WriteAllText("/a/first", "new");
        Files.CreateDirectory("/a/second");
        Files.WriteAllText("/b/first", "old");
        Files.WriteAllText("/b/second", "a file");
        Assert.That(() => Files.Move("/a", "/b", true), Throws.TypeOf<EntryAlreadyExistsException>());
        Assert.That(Files.ReadAllText("/b/first"), Is.EqualTo("old"));
        Assert.That(Files.ReadAllText("/a/first"), Is.EqualTo("new"));
    }

    [Test]
    public void Nesting_has_a_limit_everywhere() {
        string deep = string.Join('/', Enumerable.Repeat("d", 200));
        Files.CreateDirectory("/x/" + deep);
        Files.CreateDirectory("/y/" + deep);
        Assert.That(() => Files.Move("/x", "/y/" + deep + "/x"), Throws.TypeOf<InvalidDiskOperationException>());
        Assert.That(Files.DirectoryExists("/x/" + deep));
        Reopen();
        Assert.That(Files.DirectoryExists("/y/" + deep));
    }

    [Test]
    public void Statistics_respect_the_options() {
        Files.WriteAllBytes("/a/1", new byte[10]);
        Files.WriteAllBytes("/a/b/2", new byte[20]);
        Files.WriteAllBytes("/a/hidden", new byte[40]);
        Files.SetAttributes("/a/hidden", EntryAttributes.Hidden);
        Assert.That(Files.GetStatistics("/a"), Is.EqualTo(new DirectoryStatistics(3, 1, 70, 3 * 4096)));
        Assert.That(Files.GetStatistics("/a", false), Is.EqualTo(new DirectoryStatistics(2, 1, 50, 2 * 4096)));
        Assert.That(Files.GetStatistics("/a", true, false), Is.EqualTo(new DirectoryStatistics(2, 1, 30, 2 * 4096)));
    }

    [Test]
    public void Cancelling_a_write_changes_nothing() {
        using CancellationTokenSource source = new();
        source.Cancel();
        Assert.That(() => Files.WriteFile("/a", new MemoryStream([1]), cancellationToken: source.Token),
            Throws.InstanceOf<OperationCanceledException>());
        Assert.That(Files.Exists("/a"), Is.False);
    }
}
