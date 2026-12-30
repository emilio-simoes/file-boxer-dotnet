using System.CommandLine;
using FileBoxer.Cli.Commands;
using FileBoxer.Shell;

namespace FileBoxer.Cli;

/// <summary>Builds the commands, runs the requested one and converts errors to exit codes.</summary>
internal sealed class CommandLineApplication {
    private readonly ITerminal _terminal;
    private readonly GlobalOptions _options;
    private readonly RootCommand _root;

    /// <summary>Creates the application.</summary>
    /// <param name="terminal">Where to read from and write to.</param>
    /// <param name="association">The file association of the operating system.</param>
    public CommandLineApplication(ITerminal terminal, IFileAssociation association) {
        _terminal = terminal;
        _options = new GlobalOptions(terminal);
        _root = new RootCommand("Manages FileBoxer virtual disks: single files that hold a compressed and encrypted file system.");
        _options.AddTo(_root);
        ICommandGroup[] groups = [
            new DiskCommands(_options),
            new EntryCommands(_options),
            new TransferCommands(_options),
            new FindCommand(_options),
            new RecycleBinCommands(_options),
            new MaintenanceCommands(_options),
            new AssociationCommands(_options, association)
        ];

        foreach (Command command in groups.SelectMany(group => group.Create())) {
            _root.Add(command);
        }
    }

    /// <summary>Runs a command.</summary>
    /// <param name="arguments">The arguments of the program.</param>
    /// <param name="cancellationToken">Cancels the command. Ctrl+C does it too.</param>
    /// <returns>One of the values of <see cref="ExitCode"/>.</returns>
    public async Task<int> RunAsync(string[] arguments, CancellationToken cancellationToken = default) {
        ParseResult result = _root.Parse(arguments);
        if (result.Errors.Count > 0) {
            foreach (string error in result.Errors.Select(error => error.Message).Distinct()) {
                await _terminal.Error.WriteLineAsync($"fbox: {error}".AsMemory(), CancellationToken.None);
            }

            await _terminal.Error.WriteLineAsync("Use --help to see the available options.".AsMemory(), CancellationToken.None);
            return (int)ExitCode.Usage;
        }

        InvocationConfiguration configuration = new() {
            Output = _terminal.Output, Error = _terminal.Error, EnableDefaultExceptionHandler = false,
            ProcessTerminationTimeout = TimeSpan.FromSeconds(30)
        };

        try {
            _options.Validate(result);
            return await result.InvokeAsync(configuration, cancellationToken);
        } catch (Exception e) when (GetExitCode(e) is { } code) {
            await _terminal.Error.WriteLineAsync($"fbox: {e.Message}".AsMemory(), CancellationToken.None);
            return (int)code;
        }
    }

    private static ExitCode? GetExitCode(Exception exception) {
        return exception switch {
            OperationCanceledException                                              => ExitCode.Cancelled,
            UsageException or InvalidEntryPathException or ArgumentException        => ExitCode.Usage,
            EntryNotFoundException or FileNotFoundException or
                DirectoryNotFoundException                                          => ExitCode.NotFound,
            EntryAlreadyExistsException or ReadOnlyEntryException                   => ExitCode.Conflict,
            InvalidPasswordException                                                => ExitCode.Password,
            DiskFullException                                                       => ExitCode.DiskFull,
            DiskCorruptedException or InvalidDiskFormatException or
                UnsupportedDiskVersionException                                     => ExitCode.Corrupted,
            VirtualDiskException                                                    => ExitCode.Error,
            // The host reports existing files and files in use in the same way.
            IOException                                                             => ExitCode.Conflict,
            UnauthorizedAccessException or PlatformNotSupportedException            => ExitCode.Error,
            _                                                                       => null
        };
    }
}
