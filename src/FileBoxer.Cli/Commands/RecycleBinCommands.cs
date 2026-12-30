using System.CommandLine;
using FileBoxer.FileSystem;

namespace FileBoxer.Cli.Commands;

/// <summary>The commands about the recycle bin.</summary>
internal sealed class RecycleBinCommands(GlobalOptions options) : ICommandGroup {
    public IEnumerable<Command> Create() {
        yield return new Command("recycle-bin", "Manage the recycle bin. Use 'remove --recycle' to put entries in it.") {
            List(), Restore(), Delete(), Empty()
        };
    }

    private static Argument<Guid[]> Identifiers() {
        return new Argument<Guid[]>("ids") { Description = "The identifiers that the list shows.", Arity = ArgumentArity.OneOrMore };
    }

    private Command List() {
        Argument<string> disk = GlobalOptions.DiskArgument();
        return new Command("list", "List the contents of the recycle bin.") { disk }.Runs((arguments, _) => {
            using VirtualDisk opened = options.OpenForReading(arguments, arguments.GetRequiredValue(disk));
            IReadOnlyList<RecycledEntry> items = opened.RecycleBin.List();
            options.Show(arguments, items.Select(Views.ToJson), output => {
                foreach (RecycledEntry item in items) {
                    output.WriteLine($"{item.Id}  {Views.FormatDate(item.RecycledOn)}  {Views.FormatSize(item.Length),10}  {item.OriginalPath}");
                }
            });
        });
    }

    private Command Restore() {
        Argument<string> disk = GlobalOptions.DiskArgument();
        Argument<Guid[]> ids = Identifiers();
        Option<DiskPath?> target = new("--to", "-t") {
            Description = "The path to restore to, including the name. The default is the original one.",
            CustomParser = result => {
                if (DiskPath.TryParse(result.Tokens[0].Value, out DiskPath path)) {
                    return path;
                }

                result.AddError($"'{result.Tokens[0].Value}' is not a valid path.");
                return null;
            }
        };

        return new Command("restore", "Restore entries from the recycle bin.") { disk, ids, target }.Runs((arguments, _) => {
            Guid[] selected = arguments.GetRequiredValue(ids);
            DiskPath? destination = arguments.GetValue(target);
            if (destination is not null && selected.Length > 1) {
                throw new UsageException("Only one entry can be restored to a different path.");
            }

            using VirtualDisk opened = options.OpenForWriting(arguments, arguments.GetRequiredValue(disk));
            using DiskTransaction transaction = opened.BeginTransaction();
            List<VirtualEntry> restored = [.. selected.Select(id => opened.RecycleBin.Restore(id, destination))];
            transaction.Commit();
            options.Confirm(arguments, restored.Select(Views.ToJson),
                string.Join(Environment.NewLine, restored.Select(entry => $"Restored {entry.Path}.")));
        });
    }

    private Command Delete() {
        Argument<string> disk = GlobalOptions.DiskArgument();
        Argument<Guid[]> ids = Identifiers();
        return new Command("delete", "Permanently delete entries from the recycle bin.") { disk, ids }.Runs((arguments, _) => {
            using VirtualDisk opened = options.OpenForWriting(arguments, arguments.GetRequiredValue(disk));
            using DiskTransaction transaction = opened.BeginTransaction();
            Guid[] selected = arguments.GetRequiredValue(ids);
            foreach (Guid id in selected) {
                opened.RecycleBin.Delete(id);
            }

            transaction.Commit();
            options.Confirm(arguments, new { Deleted = selected.Length }, $"Deleted {selected.Length} entries.");
        });
    }

    private Command Empty() {
        Argument<string> disk = GlobalOptions.DiskArgument();
        return new Command("empty", "Permanently delete everything in the recycle bin.") { disk }.Runs((arguments, _) => {
            using VirtualDisk opened = options.OpenForWriting(arguments, arguments.GetRequiredValue(disk));
            int count = opened.RecycleBin.Empty();
            options.Confirm(arguments, new { Deleted = count }, $"Deleted {count} entries.");
        });
    }
}
