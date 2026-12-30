using System.CommandLine;

namespace FileBoxer.Cli.Commands;

/// <summary>Creates a set of related commands.</summary>
internal interface ICommandGroup {
    IEnumerable<Command> Create();
}

internal static class CommandExtensions {
    /// <summary>Sets what a command does. It runs in another thread, so Ctrl+C can be handled in the meantime.</summary>
    public static Command Runs(this Command command, Action<ParseResult, CancellationToken> action) {
        return command.Runs((arguments, cancellationToken) => {
            action(arguments, cancellationToken);
            return ExitCode.Success;
        });
    }

    public static Command Runs(this Command command, Func<ParseResult, CancellationToken, ExitCode> action) {
        command.SetAction((arguments, cancellationToken) =>
            Task.Run(() => (int)action(arguments, cancellationToken), CancellationToken.None));
        return command;
    }
}

/// <summary>Creates the arguments and options that need conversion.</summary>
internal static class Inputs {
    public static Argument<DiskPath> Path(string name, string description) {
        return new Argument<DiskPath>(name) { Description = description, CustomParser = result => ParsePath(result) };
    }

    public static Argument<DiskPath> OptionalPath(string name, string description) {
        return new Argument<DiskPath>(name) {
            Description = description + " The default is the root directory.",
            Arity = ArgumentArity.ZeroOrOne,
            DefaultValueFactory = _ => DiskPath.Root,
            CustomParser = result => ParsePath(result)
        };
    }

    public static Argument<DiskPath[]> Paths(string name, string description, bool required = true) {
        return new Argument<DiskPath[]>(name) {
            Description = description,
            Arity = required ? ArgumentArity.OneOrMore : ArgumentArity.ZeroOrMore,
            CustomParser = result => [.. result.Tokens.Select(token => ParsePath(result, token.Value))]
        };
    }

    public static Option<DiskPath> PathOption(string name, string alias, string description) {
        return new Option<DiskPath>(name, alias) { Description = description, CustomParser = result => ParsePath(result) };
    }

    public static Option<long?> Size(string name, string description) {
        return new Option<long?>(name) {
            Description = description + " For example, 500KB or 1.5GB.",
            CustomParser = result => ParseSize(result)
        };
    }

    public static long? ParseSize(System.CommandLine.Parsing.ArgumentResult result) {
        if (ByteSize.TryParse(result.Tokens[0].Value, out long bytes)) {
            return bytes;
        }

        result.AddError($"'{result.Tokens[0].Value}' is not a valid size.");
        return null;
    }

    private static DiskPath ParsePath(System.CommandLine.Parsing.ArgumentResult result) {
        return result.Tokens.Count == 0 ? DiskPath.Root : ParsePath(result, result.Tokens[0].Value);
    }

    private static DiskPath ParsePath(System.CommandLine.Parsing.ArgumentResult result, string value) {
        if (!DiskPath.TryParse(value, out DiskPath path)) {
            result.AddError($"'{value}' is not a valid path.");
        }

        return path;
    }
}
