using System.Text;
using System.Text.Json;
using FileBoxer.FileSystem;
using FileBoxer.Shell;

namespace FileBoxer.Cli.Tests;

public class CommandLineTests {
    private string _folder = "";
    private string _disk = "";
    private FakeTerminal _terminal = null!;
    private FakeAssociation _association = null!;

    [SetUp]
    public void SetUp() {
        _folder = Directory.CreateTempSubdirectory("fbox-tests-").FullName;
        _disk = Path.Combine(_folder, "test.fbox");
        _association = new FakeAssociation();
        _terminal = new FakeTerminal();
    }

    [TearDown]
    public void TearDown() {
        Directory.Delete(_folder, true);
    }

    private async Task<string> Run(params string[] arguments) {
        return await Run(ExitCode.Success, arguments);
    }

    private async Task<string> Run(ExitCode expected, params string[] arguments) {
        FakeTerminal terminal = new() { Input = _terminal.Input, CanShowProgress = _terminal.CanShowProgress };
        foreach ((string name, string value) in _terminal.Variables) {
            terminal.Variables.Add(name, value);
        }

        while (_terminal.Answers.TryDequeue(out string? answer)) {
            terminal.Answers.Enqueue(answer);
        }

        _terminal = terminal;
        int code = await new CommandLineApplication(terminal, _association).RunAsync(arguments);
        Assert.That((ExitCode)code, Is.EqualTo(expected), terminal.ErrorText.ToString());
        return terminal.OutputText.ToString().ReplaceLineEndings("\n").TrimEnd();
    }

    private async Task<JsonElement> RunJson(params string[] arguments) {
        return JsonElement.Parse(await Run([.. arguments, "--json"]));
    }

    private string CreateFile(string name, string content = "content") {
        string path = Path.Combine(_folder, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    private async Task CreateSample() {
        await Run("create", _disk);
        _terminal.Input = "hello"u8.ToArray();
        await Run("put", _disk, "/docs/a.txt");
        await Run("put", _disk, "/docs/b.md");
        await Run("put", _disk, "/c.txt");
    }

    [Test]
    public async Task Create_uses_all_the_options() {
        await Run("create", _disk, "--label", "Work", "--owner", "someone", "--cluster-size", "small", "--max-size", "10MB", "-c", "zstandard",
            "-e", "aes256gcm", "-p", "secret");
        JsonElement info = await RunJson("info", _disk, "-p", "secret");
        Assert.Multiple(() => {
            Assert.That(info.GetProperty("label").GetString(), Is.EqualTo("Work"));
            Assert.That(info.GetProperty("owner").GetString(), Is.EqualTo("someone"));
            Assert.That(info.GetProperty("maximumLength").GetInt64(), Is.EqualTo(10 * 1024 * 1024));
            Assert.That(info.GetProperty("compression").GetString(), Is.EqualTo("zstandard"));
            Assert.That(info.GetProperty("encryption").GetString(), Is.EqualTo("aes256Gcm"));
        });

        Assert.That(await Run("info", _disk, "-p", "secret"), Does.Contain("10 MB"));
        Assert.That(await Run("info", _disk, "--header"), Does.Contain("Aes256Gcm"));
    }

    [Test]
    public async Task Create_only_replaces_with_force() {
        await Run("create", _disk);
        await Run(ExitCode.Conflict, "create", _disk);
        await Run("create", _disk, "--force");
    }

    [Test]
    public async Task Passwords_can_come_from_many_places() {
        _terminal.Answers.Enqueue("secret");
        _terminal.Answers.Enqueue("secret");
        await Run("create", _disk, "-e", "ChaCha20Poly1305");
        await Run(ExitCode.Password, "list", _disk);
        await Run(ExitCode.Password, "list", _disk, "-p", "wrong");
        await Run("list", _disk, "--password-file", CreateFile("password", "secret\nignored"));
        _terminal.Input = "secret\n"u8.ToArray();
        await Run("list", _disk, "--password-stdin");
        await Run(ExitCode.Usage, "put", _disk, "/x", "--password-stdin");
        await Run(ExitCode.Usage, "list", _disk, "--password-stdin", "-p", "secret");
        _terminal.Answers.Enqueue("secret");
        await Run("list", _disk);
        _terminal.Variables.Add("FILEBOXER_PASSWORD", "secret");
        await Run("list", _disk);
        await Run("password", _disk, "--new-password-file", CreateFile("new", "changed"));
        await Run(ExitCode.Password, "list", _disk);
        await Run("list", _disk, "-p", "changed");
    }

    [Test]
    public async Task Different_passwords_are_rejected() {
        _terminal.Answers.Enqueue("one");
        _terminal.Answers.Enqueue("two");
        await Run(ExitCode.Usage, "create", _disk, "-e", "Aes256Gcm");
        Assert.That(File.Exists(_disk), Is.False);
    }

    [Test]
    public async Task Listing_formats() {
        await CreateSample();
        Assert.That(await Run("ls", _disk), Is.EqualTo("docs/\nc.txt"));
        Assert.That(await Run("ls", _disk, "/docs"), Is.EqualTo("a.txt\nb.md"));
        Assert.That(await Run("ls", _disk, "-r"), Is.EqualTo("/c.txt\n/docs/\n/docs/a.txt\n/docs/b.md"));
        Assert.That(await Run("ls", _disk, "/docs", "-l"), Does.Match(@"^---\s+5 B  \d{4}-\d\d-\d\d \d\d:\d\d  a.txt\n"));
        Assert.That(await Run("tree", _disk), Is.EqualTo("/\n├── docs/\n│   ├── a.txt\n│   └── b.md\n└── c.txt"));
        JsonElement json = await RunJson("ls", _disk);
        Assert.That(json[0].GetProperty("type").GetString(), Is.EqualTo("directory"));
        Assert.That(json[1].GetProperty("length").GetInt64(), Is.EqualTo(5));
        Assert.That((await RunJson("tree", _disk)).GetProperty("children")[0].GetProperty("children").GetArrayLength(), Is.EqualTo(2));
        await Run(ExitCode.NotFound, "ls", _disk, "/missing");
    }

    [Test]
    public async Task Files_go_in_and_out() {
        await Run("create", _disk);
        CreateFile("source/sub/file.txt", "text");
        _terminal.CanShowProgress = true;
        Assert.That(await Run("add", _disk, Path.Combine(_folder, "source"), "--to", "/in"), Is.EqualTo("Added /in/source."));
        Assert.That(_terminal.ErrorText.ToString(), Does.EndWith("\r"), "The progress is deleted at the end");
        await Run("cat", _disk, "/in/source/sub/file.txt");
        Assert.That(_terminal.BinaryText, Is.EqualTo("text"));
        await Run("extract", _disk, "-o", Path.Combine(_folder, "out"));
        Assert.That(await File.ReadAllTextAsync(Path.Combine(_folder, "out/in/source/sub/file.txt")), Is.EqualTo("text"));
        await Run(ExitCode.Conflict, "extract", _disk, "-o", Path.Combine(_folder, "out"));
        await Run("extract", _disk, "/in/source", "-o", Path.Combine(_folder, "out"), "--overwrite");
        await Run(ExitCode.Conflict, "add", _disk, Path.Combine(_folder, "source"), "-t", "/in");
        await Run(ExitCode.NotFound, "add", _disk, Path.Combine(_folder, "missing"));
    }

    [Test]
    public async Task Full_disks_have_their_own_code() {
        await Run("create", _disk, "--max-size", "100KB");
        _terminal.Input = new byte[200_000];
        await Run(ExitCode.DiskFull, "put", _disk, "/big");
    }

    [Test]
    public async Task Entries_can_be_organised() {
        await CreateSample();
        await Run("mkdir", _disk, "/x/y", "/z");
        await Run("mv", _disk, "/c.txt", "/docs/a.txt", "/x");
        await Run("cp", _disk, "/x/c.txt", "/x/copy.txt");
        await Run("rename", _disk, "/x/a.txt", "renamed.txt");
        Assert.That(await Run("ls", _disk, "/x"), Is.EqualTo("y/\nc.txt\ncopy.txt\nrenamed.txt"));
        await Run(ExitCode.NotFound, "mv", _disk, "/x/c.txt", "/x/copy.txt", "/nowhere");
        await Run(ExitCode.Conflict, "cp", _disk, "/x/c.txt", "/x/copy.txt");
        await Run("cp", _disk, "/x/c.txt", "/x/copy.txt", "--overwrite");
        await Run(ExitCode.Error, "rm", _disk, "/x");
        await Run("rm", _disk, "/x", "/z", "-r");
        Assert.That(await Run("ls", _disk), Is.EqualTo("docs/"));
    }

    [Test]
    public async Task Removing_several_entries_is_all_or_nothing() {
        await CreateSample();
        await Run(ExitCode.NotFound, "rm", _disk, "/c.txt", "/missing");
        Assert.That(await Run("ls", _disk), Does.Contain("c.txt"));
    }

    [Test]
    public async Task Attributes_can_be_changed() {
        await CreateSample();
        await Run("attrib", _disk, "/c.txt", "--hidden", "true", "--read-only", "true");
        Assert.That(await Run("ls", _disk), Is.EqualTo("docs/"));
        Assert.That(await Run("ls", _disk, "-a", "-l"), Does.Contain("-rh"));
        await Run("attrib", _disk, "/c.txt", "--hidden", "false");
        Assert.That(await Run("stat", _disk, "/c.txt"), Does.Match("Attributes: +ReadOnly\n").And.Contain("5 B (5 bytes)"));
        await Run(ExitCode.Conflict, "rm", _disk, "/c.txt");
        await Run("rm", _disk, "/c.txt", "-f");
        await Run(ExitCode.Usage, "attrib", _disk, "/docs");
        Assert.That(await Run("stat", _disk, "/docs"), Does.Contain("2 files, 0 directories"));
    }

    [Test]
    public async Task Find_supports_filters() {
        await CreateSample();
        string today = DateTime.Now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        Assert.That(await Run("find", _disk, "*.TXT"), Is.EqualTo("/c.txt\n/docs/a.txt"));
        Assert.That(await Run("find", _disk, "*.TXT", "--case-sensitive"), Is.Empty);
        Assert.That(await Run("find", _disk, "^.\\.(txt|md)$", "-m", "regex", "--in", "/docs"), Is.EqualTo("/docs/a.txt\n/docs/b.md"));
        Assert.That(await Run("find", _disk, "--type", "directory"), Is.EqualTo("/docs"));
        Assert.That(await Run("find", _disk, "--min-size", "6"), Is.Empty);
        Assert.That(await Run("find", _disk, "--max-size", "5B", "--limit", "1", "--created-since", today, "--modified-until", today),
            Is.EqualTo("/c.txt"));
        Assert.That(await RunJson("find", _disk, "b*"), Has.Property("ValueKind").EqualTo(JsonValueKind.Array));
        await Run(ExitCode.Usage, "find", _disk, "--created-since", "yesterday");
        await Run(ExitCode.Usage, "find", _disk, "(", "-m", "regex");
    }

    [Test]
    public async Task Recycled_entries_can_be_restored() {
        await CreateSample();
        await Run("rm", _disk, "/docs", "/c.txt", "--recycle");
        JsonElement items = await RunJson("recycle-bin", "list", _disk);
        Assert.That(items.GetArrayLength(), Is.EqualTo(2));
        string id = items.EnumerateArray().First(item => item.GetProperty("originalPath").GetString() == "/c.txt").GetProperty("id").GetString()!;
        Assert.That(await Run("recycle-bin", "restore", _disk, id, "--to", "/d.txt"), Is.EqualTo("Restored /d.txt."));
        await Run(ExitCode.NotFound, "recycle-bin", "delete", _disk, id);
        Assert.That(await Run("recycle-bin", "list", _disk), Does.EndWith("/docs"));
        Assert.That(await Run("recycle-bin", "empty", _disk), Is.EqualTo("Deleted 1 entries."));
    }

    [Test]
    public async Task Maintenance() {
        await CreateSample();
        string backup = Path.Combine(_folder, "test.fbak");
        await Run("backup", _disk, backup);
        await Run(ExitCode.Conflict, "backup", _disk, backup);
        await Run(ExitCode.Usage, "format", _disk);
        await Run("format", _disk, "-f");
        Assert.That(await Run("ls", _disk), Is.Empty);
        await Run(ExitCode.Conflict, "restore", backup, _disk);
        await Run("restore", backup, _disk, "--overwrite");
        Assert.That(await Run("verify", _disk), Is.EqualTo("Checked 3 files. Damaged: 0."));
        await Run("defrag", _disk);
        await Run("label", _disk, "New");
        await Run("resize", _disk, "50MB");
        JsonElement info = await RunJson("info", _disk);
        Assert.That(info.GetProperty("label").GetString(), Is.EqualTo("New"));
        Assert.That(info.GetProperty("maximumLength").GetInt64(), Is.EqualTo(50 * 1024 * 1024));
    }

    [Test]
    public async Task A_disk_cannot_be_smaller_than_its_contents() {
        await Run(ExitCode.Usage, "create", _disk, "--max-size", "1KB");
        Assert.That(_terminal.ErrorText.ToString().TrimEnd(), Is.EqualTo("fbox: The maximum size cannot be less than 64 KB."));
        Assert.That(_disk, Does.Not.Exist);

        await Run("create", _disk);
        await Run(ExitCode.Usage, "resize", _disk, "1KB");
        Assert.That(_terminal.ErrorText.ToString().TrimEnd(), Is.EqualTo("fbox: The maximum size cannot be less than 64 KB."));

        await Run("add", _disk, CreateFile("large", new string('x', 200_000)));
        long used = (await RunJson("info", _disk)).GetProperty("usedSpace").GetInt64();
        await Run(ExitCode.Usage, "resize", _disk, "100KB");
        Assert.That(_terminal.ErrorText.ToString(), Does.Contain($"({used} bytes)").And.Contain("100 KB").And.Not.Contain("Parameter"));
        await Run("resize", _disk, $"{used}");
    }

    [Test]
    public async Task Damage_is_reported() {
        await Run("create", _disk);
        _terminal.Input = Encoding.ASCII.GetBytes("FIND ME");
        await Run("put", _disk, "/bad");
        byte[] content = await File.ReadAllBytesAsync(_disk);
        content[content.AsSpan().IndexOf("FIND ME"u8)] ^= 1;
        await File.WriteAllBytesAsync(_disk, content);
        await Run(ExitCode.Corrupted, "verify", _disk);
        Assert.That(_terminal.ErrorText.ToString(), Does.Contain("/bad is damaged"));
        await Run(ExitCode.Corrupted, "cat", _disk, "/bad");
        await Run(ExitCode.Corrupted, "ls", CreateFile("not-a-disk"));
        await Run(ExitCode.NotFound, "ls", Path.Combine(_folder, "missing"));
    }

    [Test]
    public async Task Quiet_and_wrong_usage() {
        Assert.That(await Run("create", _disk, "-q"), Is.Empty);
        await Run(ExitCode.Usage, "unknown");
        await Run(ExitCode.Usage, "ls", _disk, "/a/../b");
        await Run(ExitCode.Usage, "create", _disk, "--max-size", "lots");
        await Run(ExitCode.Usage, "resize", _disk);
        await Run(ExitCode.Usage, "resize", _disk, "lots");
        await Run(ExitCode.Usage, "ls");
        Assert.That(await Run("--help"), Does.Contain("recycle-bin").And.Contain("--json"));
    }

    [Test]
    public async Task Cancelling_has_its_own_code() {
        await Run("create", _disk);
        string file = CreateFile("file");
        using CancellationTokenSource source = new();
        await source.CancelAsync();
        int code = await new CommandLineApplication(_terminal, _association).RunAsync(["add", _disk, file], source.Token);
        Assert.That((ExitCode)code, Is.EqualTo(ExitCode.Cancelled));
        using VirtualDisk disk = VirtualDisk.Open(_disk);
        Assert.That(disk.Files.Exists("/file"), Is.False);
    }

    [Test]
    public async Task The_association_can_be_changed() {
        await Run(ExitCode.NotFound, "associate", Path.Combine(_folder, "missing"));
        await Run("associate", CreateFile("app"));
        Assert.That(_association.IsAssociated);
        await Run("dissociate");
        Assert.That(_association.IsAssociated, Is.False);
    }

    private sealed class FakeAssociation : IFileAssociation {
        public bool IsSupported => true;

        public bool IsAssociated { get; private set; }

        public void Associate(string applicationPath) {
            IsAssociated = true;
        }

        public void Dissociate() {
            IsAssociated = false;
        }
    }
}
