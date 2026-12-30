using System.CommandLine;
using FileBoxer.FileSystem;

namespace FileBoxer.Cli.Commands;

/// <summary>The commands about the files and directories in a disk.</summary>
internal sealed class EntryCommands(GlobalOptions options) : ICommandGroup {
    public IEnumerable<Command> Create() {
        yield return List();
        yield return Tree();
        yield return Status();
        yield return MakeDirectory();
        yield return Remove();
        yield return Relocate("move", "mv", "Move files and directories.", "Moved", (files, source, target, overwrite) =>
            files.Move(source, target, overwrite));
        yield return Relocate("copy", "cp", "Copy files and directories.", "Copied", (files, source, target, overwrite) =>
            files.Copy(source, target, overwrite));
        yield return Rename();
        yield return Attributes();
    }

    private Command List() {
        Argument<string> disk = GlobalOptions.DiskArgument();
        Argument<DiskPath> path = Inputs.OptionalPath("path", "The directory to list.");
        Option<bool> all = new("--all", "-a") { Description = "Include hidden entries." };
        Option<bool> details = new("--long", "-l") { Description = "Show attributes, sizes and dates." };
        Option<bool> recursive = new("--recursive", "-r") { Description = "List the subdirectories too." };
        Command command = new("list", "List the contents of a directory.") { disk, path, all, details, recursive };
        command.Aliases.Add("ls");
        return command.Runs((arguments, cancellationToken) => {
            using VirtualDisk opened = options.OpenForReading(arguments, arguments.GetRequiredValue(disk));
            DiskPath directory = arguments.GetValue(path);
            bool isRecursive = arguments.GetValue(recursive);
            IReadOnlyList<VirtualEntry> entries = isRecursive ?
                opened.Finder.Find(new Search.SearchQuery { Directory = directory, IncludeHidden = arguments.GetValue(all) }, cancellationToken) :
                opened.Files.List(directory, arguments.GetValue(all));

            options.Show(arguments, entries.Select(Views.ToJson), output => {
                foreach (VirtualEntry entry in entries) {
                    string name = (isRecursive ? entry.Path.Value : entry.Name) + (entry.Kind == EntryKind.Directory ? "/" : "");
                    output.WriteLine(arguments.GetValue(details) ? Views.ToLine(entry, name) : name);
                }
            });
        });
    }

    private Command Tree() {
        Argument<string> disk = GlobalOptions.DiskArgument();
        Argument<DiskPath> path = Inputs.OptionalPath("path", "The directory to start from.");
        Option<bool> all = new("--all", "-a") { Description = "Include hidden entries." };
        return new Command("tree", "Show a directory and its contents as a tree.") { disk, path, all }.Runs((arguments, _) => {
            using VirtualDisk opened = options.OpenForReading(arguments, arguments.GetRequiredValue(disk));
            VirtualEntry root = opened.Files.GetDirectory(arguments.GetValue(path));
            bool includeHidden = arguments.GetValue(all);
            options.Show(arguments, ToJson(root), output => {
                output.WriteLine(root.Path.Value);
                Write(output, root, "");
            });
            return;

            object ToJson(VirtualEntry entry) {
                return entry.Kind == EntryKind.File ?
                    new { entry.Name, Type = entry.Kind } :
                    new { entry.Name, Type = entry.Kind, Children = opened.Files.List(entry.Path, includeHidden).Select(ToJson) };
            }

            void Write(TextWriter output, VirtualEntry directory, string indentation) {
                IReadOnlyList<VirtualEntry> children = opened.Files.List(directory.Path, includeHidden);
                for (int i = 0; i < children.Count; i++) {
                    bool isLast = i == children.Count - 1;
                    bool isDirectory = children[i].Kind == EntryKind.Directory;
                    output.WriteLine($"{indentation}{(isLast ? "└── " : "├── ")}{children[i].Name}{(isDirectory ? "/" : "")}");
                    if (isDirectory) {
                        Write(output, children[i], indentation + (isLast ? "    " : "│   "));
                    }
                }
            }
        });
    }

    private Command Status() {
        Argument<string> disk = GlobalOptions.DiskArgument();
        Argument<DiskPath> path = Inputs.Path("path", "The file or directory.");
        return new Command("stat", "Show the properties of a file or directory.") { disk, path }.Runs((arguments, _) => {
            using VirtualDisk opened = options.OpenForReading(arguments, arguments.GetRequiredValue(disk));
            VirtualEntry entry = opened.Files.GetEntry(arguments.GetValue(path));
            DirectoryStatistics? contents = entry.Kind == EntryKind.Directory ? opened.Files.GetStatistics(entry.Path) : null;
            long length = (entry as FileEntry)?.Length ?? contents!.Length;
            long sizeOnDisk = (entry as FileEntry)?.SizeOnDisk ?? contents!.SizeOnDisk;
            List<(string, object?)> properties = [
                ("Path", entry.Path), ("Type", entry.Kind), ("Size", $"{Views.FormatSize(length)} ({length} bytes)"),
                ("Size on disk", $"{Views.FormatSize(sizeOnDisk)} ({sizeOnDisk} bytes)")
            ];

            if (contents is not null) {
                properties.Add(("Contents", $"{contents.Files} files, {contents.Directories} directories"));
            }

            properties.AddRange([
                ("Owner", entry.Owner), ("Attributes", entry.Attributes), ("Created", Views.FormatDate(entry.CreatedOn)),
                ("Modified", Views.FormatDate(entry.ModifiedOn)), ("Accessed", Views.FormatDate(entry.AccessedOn))
            ]);

            options.Show(arguments, new { Entry = Views.ToJson(entry), Contents = contents },
                output => Views.WriteProperties(output, [.. properties]));
        });
    }

    private Command MakeDirectory() {
        Argument<string> disk = GlobalOptions.DiskArgument();
        Argument<DiskPath[]> paths = Inputs.Paths("paths", "The directories to create.");
        return new Command("mkdir", "Create directories and their missing parents.") { disk, paths }.Runs((arguments, _) => {
            using VirtualDisk opened = options.OpenForWriting(arguments, arguments.GetRequiredValue(disk));
            using DiskTransaction transaction = opened.BeginTransaction();
            List<DirectoryEntry> created = [.. arguments.GetRequiredValue(paths).Select(opened.Files.CreateDirectory)];
            transaction.Commit();
            options.Confirm(arguments, created.Select(Views.ToJson), $"Created {Describe(created.Select(entry => entry.Path))}.");
        });
    }

    private Command Remove() {
        Argument<string> disk = GlobalOptions.DiskArgument();
        Argument<DiskPath[]> paths = Inputs.Paths("paths", "The files and directories to delete.");
        Option<bool> recursive = new("--recursive", "-r") { Description = "Delete directories with their contents." };
        Option<bool> force = new("--force", "-f") { Description = "Delete read-only entries too." };
        Option<bool> recycle = new("--recycle") { Description = "Move them to the recycle bin, where they can be restored from." };
        Command command = new("remove", "Delete files and directories.") { disk, paths, recursive, force, recycle };
        command.Aliases.Add("rm");
        return command.Runs((arguments, _) => {
            using VirtualDisk opened = options.OpenForWriting(arguments, arguments.GetRequiredValue(disk));
            DiskPath[] selected = arguments.GetRequiredValue(paths);
            using DiskTransaction transaction = opened.BeginTransaction();
            foreach (DiskPath path in selected) {
                if (arguments.GetValue(recycle)) {
                    opened.RecycleBin.Recycle(path, arguments.GetValue(force));
                } else {
                    opened.Files.Delete(path, arguments.GetValue(recursive), arguments.GetValue(force));
                }
            }

            transaction.Commit();
            options.Confirm(arguments, new { Removed = selected.Select(path => path.Value) }, $"Removed {Describe(selected)}.");
        });
    }

    private Command Relocate(string name, string alias, string description, string verb,
        Func<IVirtualFileSystem, DiskPath, DiskPath, bool, VirtualEntry> relocate) {
        Argument<string> disk = GlobalOptions.DiskArgument();
        Argument<DiskPath[]> paths = Inputs.Paths("paths",
            "One or more sources, followed by the destination. If the destination is a directory, they go inside it.");
        paths.Arity = new ArgumentArity(2, 100_000);
        Option<bool> overwrite = new("--overwrite") { Description = "Replace existing files and merge existing directories." };
        Command command = new(name, description) { disk, paths, overwrite };
        command.Aliases.Add(alias);
        return command.Runs((arguments, _) => {
            using VirtualDisk opened = options.OpenForWriting(arguments, arguments.GetRequiredValue(disk));
            DiskPath[] all = arguments.GetRequiredValue(paths);
            DiskPath destination = all[^1];
            bool intoDirectory = opened.Files.DirectoryExists(destination);
            if (all.Length > 2 && !intoDirectory) {
                throw new EntryNotFoundException(destination);
            }

            using DiskTransaction transaction = opened.BeginTransaction();
            List<VirtualEntry> results = [];
            foreach (DiskPath source in all[..^1]) {
                DiskPath target = intoDirectory && !source.IsRoot ? destination.Combine(source.Name) : destination;
                results.Add(relocate(opened.Files, source, target, arguments.GetValue(overwrite)));
            }

            transaction.Commit();
            options.Confirm(arguments, results.Select(Views.ToJson), $"{verb} {Describe(all[..^1])} to {destination}.");
        });
    }

    private Command Rename() {
        Argument<string> disk = GlobalOptions.DiskArgument();
        Argument<DiskPath> path = Inputs.Path("path", "The file or directory.");
        Argument<string> name = new("name") { Description = "The new name." };
        return new Command("rename", "Change the name of a file or directory.") { disk, path, name }.Runs((arguments, _) => {
            using VirtualDisk opened = options.OpenForWriting(arguments, arguments.GetRequiredValue(disk));
            VirtualEntry entry = opened.Files.Rename(arguments.GetValue(path), arguments.GetRequiredValue(name));
            options.Confirm(arguments, Views.ToJson(entry), $"Renamed {arguments.GetValue(path)} to {entry.Name}.");
        });
    }

    private Command Attributes() {
        Argument<string> disk = GlobalOptions.DiskArgument();
        Argument<DiskPath[]> paths = Inputs.Paths("paths", "The files and directories.");
        Option<bool?> hidden = new("--hidden") { Description = "Whether they are hidden (true or false)." };
        Option<bool?> readOnly = new("--read-only") { Description = "Whether they are read-only (true or false)." };
        Command command = new("attrib", "Change the attributes of files and directories.") { disk, paths, hidden, readOnly };
        command.Validators.Add(result => {
            if (result.GetResult(hidden) is null && result.GetResult(readOnly) is null) {
                result.AddError("Use --hidden or --read-only to choose what to change.");
            }
        });

        return command.Runs((arguments, _) => {
            using VirtualDisk opened = options.OpenForWriting(arguments, arguments.GetRequiredValue(disk));
            using DiskTransaction transaction = opened.BeginTransaction();
            List<VirtualEntry> changed = [];
            foreach (DiskPath path in arguments.GetRequiredValue(paths)) {
                EntryAttributes attributes = opened.Files.GetEntry(path).Attributes;
                attributes = Apply(attributes, EntryAttributes.Hidden, arguments.GetValue(hidden));
                attributes = Apply(attributes, EntryAttributes.ReadOnly, arguments.GetValue(readOnly));
                changed.Add(opened.Files.SetAttributes(path, attributes));
            }

            transaction.Commit();
            options.Confirm(arguments, changed.Select(Views.ToJson), $"Changed {Describe(changed.Select(entry => entry.Path))}.");
        });

        static EntryAttributes Apply(EntryAttributes attributes, EntryAttributes flag, bool? value) {
            return value switch {
                true  => attributes | flag,
                false => attributes & ~flag,
                null  => attributes
            };
        }
    }

    private static string Describe(IEnumerable<DiskPath> paths) {
        List<DiskPath> all = [.. paths];
        return all.Count == 1 ? all[0].Value : $"{all.Count} entries";
    }
}
