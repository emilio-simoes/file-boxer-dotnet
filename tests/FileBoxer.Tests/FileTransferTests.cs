using FileBoxer.FileSystem;
using FileBoxer.Transfer;

namespace FileBoxer.Tests;

public class FileTransferTests : DiskTest {
    private static readonly DateTime Date = new(2001, 2, 3, 4, 5, 6, DateTimeKind.Utc);

    private VirtualDisk _disk = null!;

    private string Output => Path.Combine(Folder, "output");

    [SetUp]
    public void SetUp() {
        _disk = CreateDisk(Options(compression: CompressionType.Zstandard));
    }

    [TearDown]
    public void TearDown() {
        _disk.Dispose();
    }

    [Test]
    public void Directories_survive_a_round_trip() {
        CreateHostFile("source/a.txt", RandomBytes(200_000));
        CreateHostFile("source/sub/empty", []);
        Directory.CreateDirectory(Path.Combine(Folder, "source/nothing"));
        File.SetLastWriteTimeUtc(Path.Combine(Folder, "source/a.txt"), Date);
        Directory.SetLastWriteTimeUtc(Path.Combine(Folder, "source/sub"), Date);

        IReadOnlyList<VirtualEntry> added = _disk.Transfer.Import([Path.Combine(Folder, "source") + "/"], "/target");
        Assert.That(Paths(added), Is.EqualTo(new[] { "/target/source" }));
        Assert.That(_disk.Files.GetEntry("/target/source/a.txt").ModifiedOn.UtcDateTime, Is.EqualTo(Date));
        Assert.That(_disk.Files.GetEntry("/target/source/sub").ModifiedOn.UtcDateTime, Is.EqualTo(Date));

        Assert.That(_disk.Transfer.Export(["/target/source"], Output), Is.EqualTo(new[] { Path.Combine(Output, "source") }));
        Assert.That(File.ReadAllBytes(Path.Combine(Output, "source/a.txt")), Is.EqualTo(RandomBytes(200_000)));
        Assert.That(new FileInfo(Path.Combine(Output, "source/sub/empty")).Length, Is.Zero);
        Assert.That(Directory.Exists(Path.Combine(Output, "source/nothing")));
        Assert.That(File.GetLastWriteTimeUtc(Path.Combine(Output, "source/a.txt")), Is.EqualTo(Date));
        Assert.That(Directory.GetLastWriteTimeUtc(Path.Combine(Output, "source/sub")), Is.EqualTo(Date));
        Assert.That(Directory.GetFiles(Output, "*.tmp", SearchOption.AllDirectories), Is.Empty);
    }

    [Test]
    public void Exporting_the_root_extracts_everything() {
        _disk.Files.WriteAllText("/a", "1");
        _disk.Files.WriteAllText("/b/c", "2");
        _disk.Files.WriteAllText("/hidden", "3");
        _disk.Files.SetAttributes("/hidden", EntryAttributes.Hidden);
        _disk.Transfer.Export(["/"], Output, new TransferOptions { IncludeHidden = false });
        Assert.That(File.ReadAllText(Path.Combine(Output, "b/c")), Is.EqualTo("2"));
        Assert.That(File.Exists(Path.Combine(Output, "hidden")), Is.False);
    }

    [Test]
    public void A_failed_import_adds_nothing() {
        string first = CreateHostFile("first");
        string second = CreateHostFile("second");
        _disk.Files.WriteAllText("/second", "existing");
        Assert.That(() => _disk.Transfer.Import([first, second], "/"), Throws.TypeOf<EntryAlreadyExistsException>());
        Assert.That(_disk.Files.Exists("/first"), Is.False);
        Assert.That(() => _disk.Transfer.Import([first, "/missing-file"], "/"), Throws.TypeOf<FileNotFoundException>());
        _disk.Transfer.Import([first, second], "/", new TransferOptions { Overwrite = true });
        Assert.That(_disk.Files.ReadAllBytes("/second"), Is.EqualTo(new byte[] { 1, 2, 3 }));
    }

    [Test]
    public void Exporting_does_not_replace_files_unless_asked() {
        _disk.Files.WriteAllText("/a", "new");
        string existing = CreateHostFile("output/a");
        Assert.That(() => _disk.Transfer.Export(["/a"], Output), Throws.InstanceOf<IOException>());
        Assert.That(File.ReadAllBytes(existing), Is.EqualTo(new byte[] { 1, 2, 3 }));
        _disk.Transfer.Export(["/a"], Output, new TransferOptions { Overwrite = true });
        Assert.That(File.ReadAllText(existing), Is.EqualTo("new"));
    }

    [Test]
    public void Links_to_directories_are_not_followed() {
        CreateHostFile("source/file");
        Directory.CreateSymbolicLink(Path.Combine(Folder, "source/loop"), Path.Combine(Folder, "source"));
        File.CreateSymbolicLink(Path.Combine(Folder, "source/broken"), Path.Combine(Folder, "missing"));
        _disk.Transfer.Import([Path.Combine(Folder, "source")], "/");
        Assert.That(Paths(_disk.Files.List("/source")), Is.EqualTo(new[] { "/source/file" }));
    }

    [Test]
    public void Links_to_files_import_the_contents_with_the_name_of_the_link() {
        string file = CreateHostFile("file", RandomBytes(5000));
        Directory.CreateDirectory(Path.Combine(Folder, "source"));
        string link = Path.Combine(Folder, "source/link");
        File.CreateSymbolicLink(link, file);
        string circle = Path.Combine(Folder, "source/circle");
        File.CreateSymbolicLink(circle, circle);
        ProgressLog progress = new();
        _disk.Transfer.Import([Path.Combine(Folder, "source"), link], "/", progress: progress);
        Assert.That(_disk.Files.ReadAllBytes("/source/link"), Is.EqualTo(RandomBytes(5000)));
        Assert.That(_disk.Files.ReadAllBytes("/link"), Is.EqualTo(RandomBytes(5000)));
        Assert.That(_disk.Files.Exists("/source/circle"), Is.False);
        Assert.That(progress.Reports[^1].TotalBytes, Is.EqualTo(10_000));
        Assert.That(() => _disk.Transfer.Import([circle], "/"), Throws.TypeOf<FileNotFoundException>());
    }

    [Test]
    public void Progress_reaches_the_end() {
        CreateHostFile("source/a", RandomBytes(2_500_000));
        CreateHostFile("source/b", RandomBytes(500_000));
        ProgressLog import = new();
        _disk.Transfer.Import([Path.Combine(Folder, "source")], "/", progress: import);
        ProgressLog export = new();
        _disk.Transfer.Export(["/source"], Output, progress: export);
        foreach (ProgressLog log in new[] { import, export }) {
            Assert.That(log.Reports, Has.Count.GreaterThan(4));
            Assert.That(log.Reports.Select(report => report.Fraction), Is.Ordered);
            Assert.That(log.Reports[^1].Fraction, Is.EqualTo(1));
            Assert.That(log.Reports[^1], Has.Property("CompletedItems").EqualTo(2).And.Property("CompletedBytes").EqualTo(3_000_000));
        }
    }

    [Test]
    public void Cancelling_leaves_no_partial_files() {
        CreateHostFile("source/a", RandomBytes(5_000_000));
        using CancellationTokenSource source = new();
        ProgressLog progress = new(report => {
            if (report.CompletedBytes > 0) {
                source.Cancel();
            }
        });

        Assert.That(() => _disk.Transfer.Import([Path.Combine(Folder, "source")], "/", null, progress, source.Token),
            Throws.InstanceOf<OperationCanceledException>());
        Assert.That(_disk.Files.List("/"), Is.Empty);
        Assert.That(_disk.Info.UsedSpace, Is.LessThan(20_000));

        _disk.Transfer.Import([Path.Combine(Folder, "source")], "/");
        using CancellationTokenSource other = new();
        progress = new ProgressLog(report => {
            if (report.CompletedBytes > 0) {
                other.Cancel();
            }
        });

        Assert.That(() => _disk.Transfer.Export(["/source"], Output, null, progress, other.Token),
            Throws.InstanceOf<OperationCanceledException>());
        Assert.That(Directory.GetFiles(Output, "*", SearchOption.AllDirectories), Is.Empty);
    }

    [Test]
    public void Dates_can_be_ignored() {
        File.SetLastWriteTimeUtc(CreateHostFile("a"), Date);
        _disk.Transfer.Import([Path.Combine(Folder, "a")], "/", new TransferOptions { PreserveDates = false });
        Assert.That(_disk.Files.GetEntry("/a").ModifiedOn, Is.EqualTo(Clock.Now));
    }

    private sealed class ProgressLog(Action<OperationProgress>? onReport = null) : IProgress<OperationProgress> {
        public List<OperationProgress> Reports { get; } = [];

        public void Report(OperationProgress value) {
            Reports.Add(value);
            onReport?.Invoke(value);
        }
    }
}
