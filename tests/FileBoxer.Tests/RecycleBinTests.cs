using FileBoxer.FileSystem;
using FileBoxer.Storage;

namespace FileBoxer.Tests;

public class RecycleBinTests : DiskTest {
    private VirtualDisk _disk = null!;

    [SetUp]
    public void SetUp() {
        _disk = CreateDisk();
        _disk.Files.WriteAllText("/a/b/file$1$.txt", "text");
    }

    [TearDown]
    public void TearDown() {
        _disk.Dispose();
    }

    [Test]
    public void Recycled_entries_leave_the_file_system_and_survive_reopening() {
        _disk.RecycleBin.Recycle("/a/b");
        _disk.Dispose();
        _disk = OpenDisk();
        Assert.That(_disk.Files.Exists("/a/b"), Is.False);
        RecycledEntry item = _disk.RecycleBin.List().Single();
        Assert.That(item.OriginalPath.Value, Is.EqualTo("/a/b"));
        Assert.That(item.Entry.Kind, Is.EqualTo(EntryKind.Directory));
        Assert.That(item.Length, Is.EqualTo(4));
        Assert.That(item.RecycledOn, Is.EqualTo(Clock.Now));
        _disk.RecycleBin.Restore(item.Id);
        Assert.That(_disk.Files.ReadAllText("/a/b/file$1$.txt"), Is.EqualTo("text"));
        Assert.That(_disk.RecycleBin.List(), Is.Empty);
    }

    [Test]
    public void Restoring_recreates_missing_directories() {
        Guid id = _disk.RecycleBin.Recycle("/a/b/file$1$.txt").Id;
        _disk.Files.Delete("/a", true);
        Assert.That(_disk.RecycleBin.Restore(id).Path.Value, Is.EqualTo("/a/b/file$1$.txt"));
    }

    [Test]
    public void Restoring_does_not_replace_anything() {
        Guid id = _disk.RecycleBin.Recycle("/a").Id;
        _disk.Files.WriteAllText("/a", "a new file");
        Assert.That(() => _disk.RecycleBin.Restore(id), Throws.TypeOf<EntryAlreadyExistsException>());
        Assert.That(_disk.RecycleBin.List(), Has.Count.EqualTo(1));
        Assert.That(_disk.RecycleBin.Restore(id, "/elsewhere/z").Name, Is.EqualTo("z"));
        Assert.That(_disk.Files.ReadAllText("/elsewhere/z/b/file$1$.txt"), Is.EqualTo("text"));
    }

    [Test]
    public void The_same_path_can_be_recycled_many_times() {
        for (int i = 0; i < 3; i++) {
            Clock.Now += TimeSpan.FromMinutes(1);
            _disk.Files.WriteAllText("/x", $"{i}");
            _disk.RecycleBin.Recycle("/x");
        }

        IReadOnlyList<RecycledEntry> items = _disk.RecycleBin.List();
        Assert.That(items.Select(item => item.OriginalPath.Value), Is.All.EqualTo("/x"));
        Assert.That(items, Is.Ordered.Descending.By(nameof(RecycledEntry.RecycledOn)));
        _disk.RecycleBin.Restore(items[0].Id);
        Assert.That(_disk.Files.ReadAllText("/x"), Is.EqualTo("2"));
    }

    [Test]
    public void Emptying_frees_the_space() {
        _disk.Files.WriteAllBytes("/large", RandomBytes(500_000));
        _disk.Files.WriteAllBytes("/other", RandomBytes(500_000, 2));
        _disk.RecycleBin.Recycle("/large");
        Guid id = _disk.RecycleBin.Recycle("/other").Id;
        Assert.That(_disk.Info.UsedSpace, Is.GreaterThan(1_000_000));
        _disk.RecycleBin.Delete(id);
        Assert.That(_disk.Info.UsedSpace, Is.LessThan(600_000));
        Assert.That(_disk.RecycleBin.Empty(), Is.EqualTo(1));
        Assert.That(_disk.Info.UsedSpace, Is.LessThan(100_000));
        Assert.That(() => _disk.RecycleBin.Delete(id), Throws.TypeOf<EntryNotFoundException>());
    }

    [Test]
    public void Identifiers_are_stored_in_the_standard_order() {
        Guid id = _disk.RecycleBin.Recycle("/a/b").Id;
        _disk.Dispose();
        byte[] content = File.ReadAllBytes(DiskFile);
        Assert.That(content.AsSpan(DiskHeader.ReservedLength).IndexOf(id.ToByteArray(true)), Is.Not.Negative);
        _disk = OpenDisk();
        Assert.That(_disk.RecycleBin.List().Single().Id, Is.EqualTo(id));
    }

    [Test]
    public void The_root_cannot_be_recycled() {
        Assert.That(() => _disk.RecycleBin.Recycle("/"), Throws.TypeOf<InvalidDiskOperationException>());
    }
}
