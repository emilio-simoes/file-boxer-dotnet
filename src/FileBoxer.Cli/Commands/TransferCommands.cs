using System.CommandLine;
using FileBoxer.Transfer;

namespace FileBoxer.Cli.Commands;

/// <summary>The commands that move contents between the host and a disk.</summary>
internal sealed class TransferCommands(GlobalOptions options) : ICommandGroup {
    public IEnumerable<Command> Create() {
        yield return Add();
        yield return Extract();
        yield return Show();
        yield return Put();
    }

    private Command Add() {
        Argument<string> disk = GlobalOptions.DiskArgument();
        Argument<string[]> sources = new("sources") {
            Description = "The files and directories to add.", Arity = ArgumentArity.OneOrMore
        };

        Option<DiskPath> target = Inputs.PathOption("--to", "-t", "The directory of the disk that receives them. The default is the root.");
        Option<bool> overwrite = new("--overwrite") { Description = "Replace existing files." };
        return new Command("add", "Add files and directories to a virtual disk.") { disk, sources, target, overwrite }
            .Runs((arguments, cancellationToken) => {
                using VirtualDisk opened = options.OpenForWriting(arguments, arguments.GetRequiredValue(disk));
                IReadOnlyList<VirtualEntry> added;
                using (ProgressLine progress = options.CreateProgress(arguments)) {
                    added = opened.Transfer.Import(arguments.GetRequiredValue(sources), arguments.GetValue(target),
                        new TransferOptions { Overwrite = arguments.GetValue(overwrite) }, progress, cancellationToken);
                }

                options.Confirm(arguments, added.Select(Views.ToJson),
                    string.Join(Environment.NewLine, added.Select(entry => $"Added {entry.Path}.")));
            });
    }

    private Command Extract() {
        Argument<string> disk = GlobalOptions.DiskArgument();
        Argument<DiskPath[]> paths = Inputs.Paths("paths", "The files and directories to extract. The default is everything.", false);
        Option<string> output = new("--output", "-o") {
            Description = "The host directory that receives them. The default is the current one.", DefaultValueFactory = _ => "."
        };

        Option<bool> overwrite = new("--overwrite") { Description = "Replace existing files." };
        return new Command("extract", "Extract files and directories from a virtual disk.") { disk, paths, output, overwrite }
            .Runs((arguments, cancellationToken) => {
                using VirtualDisk opened = options.OpenForReading(arguments, arguments.GetRequiredValue(disk));
                DiskPath[] selected = arguments.GetValue(paths) is { Length: > 0 } given ? given : [DiskPath.Root];
                IReadOnlyList<string> created;
                using (ProgressLine progress = options.CreateProgress(arguments)) {
                    created = opened.Transfer.Export(selected, arguments.GetRequiredValue(output),
                        new TransferOptions { Overwrite = arguments.GetValue(overwrite) }, progress, cancellationToken);
                }

                options.Confirm(arguments, new { Extracted = created },
                    string.Join(Environment.NewLine, created.Select(path => $"Extracted '{path}'.")));
            });
    }

    private Command Show() {
        Argument<string> disk = GlobalOptions.DiskArgument();
        Argument<DiskPath> path = Inputs.Path("path", "The file.");
        return new Command("cat", "Write the contents of a file to the standard output.") { disk, path }.Runs((arguments, _) => {
            using VirtualDisk opened = options.OpenForReading(arguments, arguments.GetRequiredValue(disk));
            using Stream content = opened.Files.OpenRead(arguments.GetValue(path));
            using Stream output = options.Terminal.OpenOutput();
            content.CopyTo(output);
        });
    }

    private Command Put() {
        Argument<string> disk = GlobalOptions.DiskArgument();
        Argument<DiskPath> path = Inputs.Path("path", "The file to create.");
        Option<bool> overwrite = new("--overwrite") { Description = "Replace the file if it exists." };
        return new Command("put", "Create a file with the contents of the standard input.") { disk, path, overwrite }
            .Runs((arguments, cancellationToken) => {
                if (options.UsesInputForPassword(arguments)) {
                    throw new UsageException("The standard input cannot have both the password and the contents of the file.");
                }

                using VirtualDisk opened = options.OpenForWriting(arguments, arguments.GetRequiredValue(disk));
                using Stream input = options.Terminal.OpenInput();
                FileEntry file = opened.Files.WriteFile(arguments.GetValue(path), input, arguments.GetValue(overwrite), cancellationToken);
                options.Confirm(arguments, Views.ToJson(file), $"Created {file.Path}.");
            });
    }
}
