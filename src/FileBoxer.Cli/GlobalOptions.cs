using System.CommandLine;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FileBoxer.Cli;

/// <summary>The options that every command has, and what the commands do with them: open disks and show results.</summary>
internal sealed class GlobalOptions(ITerminal terminal) {
    public const string PasswordVariable = "FILEBOXER_PASSWORD";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    private readonly Option<string?> _password = new("--password", "-p") {
        Description = $"The password of the disk. Other users of the computer may see it, so prefer the {PasswordVariable} variable, " +
            "--password-file or --password-stdin.",
        Recursive = true
    };

    private readonly Option<FileInfo?> _passwordFile = new("--password-file") {
        Description = "A file with the password in the first line.", Recursive = true
    };

    private readonly Option<bool> _passwordInput = new("--password-stdin") {
        Description = "Read the password from the first line of the standard input.", Recursive = true
    };

    private readonly Option<bool> _json = new("--json") { Description = "Show the results as JSON.", Recursive = true };

    private readonly Option<bool> _quiet = new("--quiet", "-q") {
        Description = "Show only errors and requested information.", Recursive = true
    };

    public ITerminal Terminal => terminal;

    public void AddTo(Command root) {
        root.Add(_password);
        root.Add(_passwordFile);
        root.Add(_passwordInput);
        root.Add(_json);
        root.Add(_quiet);
    }

    /// <summary>Checks the options together. Validators of the root command do not run when a subcommand is used.</summary>
    public void Validate(ParseResult arguments) {
        Option[] sources = [_password, _passwordFile, _passwordInput];
        if (sources.Count(option => arguments.GetResult(option) is { Implicit: false }) > 1) {
            throw new UsageException("Use only one of --password, --password-file and --password-stdin.");
        }
    }

    /// <summary>Creates the argument that all the commands about a disk start with.</summary>
    public static Argument<string> DiskArgument() {
        return new Argument<string>("disk") { Description = "The path of the virtual disk file." };
    }

    public VirtualDisk OpenForReading(ParseResult arguments, string path) {
        return Open(arguments, path, true);
    }

    public VirtualDisk OpenForWriting(ParseResult arguments, string path) {
        return Open(arguments, path, false);
    }

    public bool UsesInputForPassword(ParseResult arguments) {
        return arguments.GetValue(_passwordInput);
    }

    /// <summary>Gets the password from the options, the environment or, as a last resort, the person at the terminal.</summary>
    public string? GetPassword(ParseResult arguments, string question = "Password: ", bool confirm = false) {
        if (arguments.GetValue(_password) is { } password) {
            return password;
        }

        if (arguments.GetValue(_passwordFile) is { } file) {
            return File.ReadLines(file.FullName).FirstOrDefault();
        }

        if (arguments.GetValue(_passwordInput)) {
            using StreamReader reader = new(terminal.OpenInput(), Encoding.UTF8);
            return reader.ReadLine();
        }

        return terminal.GetVariable(PasswordVariable) is { Length: > 0 } variable ? variable : AskPassword(question, confirm);
    }

    public string? AskPassword(string question, bool confirm) {
        if (!terminal.CanAsk) {
            return null;
        }

        string password = terminal.AskPassword(question);
        return confirm && terminal.AskPassword("Repeat the password: ") != password ?
            throw new UsageException("The passwords are not the same.") :
            password;
    }

    /// <summary>Shows information that was asked for, as JSON or as text.</summary>
    public void Show(ParseResult arguments, object value, Action<TextWriter> writeText) {
        if (arguments.GetValue(_json)) {
            terminal.Output.WriteLine(JsonSerializer.Serialize(value, JsonOptions));
        } else {
            writeText(terminal.Output);
        }
    }

    /// <summary>Confirms that something was done. The text is not shown in quiet mode.</summary>
    public void Confirm(ParseResult arguments, object value, string text) {
        Show(arguments, value, output => {
            if (!arguments.GetValue(_quiet)) {
                output.WriteLine(text);
            }
        });
    }

    public ProgressLine CreateProgress(ParseResult arguments) {
        return new ProgressLine(terminal.CanShowProgress && !arguments.GetValue(_quiet) && !arguments.GetValue(_json) ? terminal.Error : null);
    }

    private VirtualDisk Open(ParseResult arguments, string path, bool readOnly) {
        string? password = VirtualDisk.ReadHeader(path).IsEncrypted ? GetPassword(arguments) : null;
        return VirtualDisk.Open(path, password, readOnly);
    }
}
