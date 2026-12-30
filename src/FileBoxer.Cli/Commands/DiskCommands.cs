using System.CommandLine;

namespace FileBoxer.Cli.Commands;

/// <summary>The commands about a disk as a whole.</summary>
internal sealed class DiskCommands(GlobalOptions options) : ICommandGroup {
    public IEnumerable<Command> Create() {
        yield return CreateDisk();
        yield return Information();
        yield return Label();
        yield return Resize();
        yield return Password();
    }

    private Command CreateDisk() {
        Argument<string> disk = GlobalOptions.DiskArgument();
        Option<string?> label = new("--label", "-l") { Description = "The label. The default is the name of the file." };
        Option<string?> owner = new("--owner") { Description = "The owner. The default is the current user." };
        Option<ClusterSize> clusterSize = new("--cluster-size") {
            Description = "The size of the storage unit. Small clusters waste less space with small files.",
            DefaultValueFactory = _ => ClusterSize.Default
        };

        Option<long?> maximum = Inputs.Size("--max-size", "The maximum size of the disk.");
        Option<CompressionType> compression = new("--compression", "-c") {
            Description = "The compression algorithm.", DefaultValueFactory = _ => CompressionType.None
        };

        Option<EncryptionType> encryption = new("--encryption", "-e") {
            Description = "The encryption algorithm. It requires a password.", DefaultValueFactory = _ => EncryptionType.None
        };

        Option<bool> force = new("--force", "-f") { Description = "Replace the file if it already exists." };
        return new Command("create", "Create a virtual disk.") {
            disk, label, owner, clusterSize, maximum, compression, encryption, force
        }.Runs((arguments, _) => {
            VirtualDiskOptions defaults = new();
            EncryptionType selected = arguments.GetValue(encryption);
            using VirtualDisk created = VirtualDisk.Create(arguments.GetRequiredValue(disk), defaults with {
                Label = arguments.GetValue(label),
                Owner = arguments.GetValue(owner) ?? Environment.UserName,
                ClusterSize = arguments.GetValue(clusterSize),
                MaximumLength = EnsureValidMaximum(arguments.GetValue(maximum) ?? defaults.MaximumLength),
                Compression = arguments.GetValue(compression),
                Encryption = selected,
                Password = selected == EncryptionType.None ? null : options.GetPassword(arguments, "New password: ", true),
                Overwrite = arguments.GetValue(force)
            });

            options.Confirm(arguments, created.Info, $"Created '{created.Info.Location}'.");
        });
    }

    private Command Information() {
        Argument<string> disk = GlobalOptions.DiskArgument();
        Option<bool> header = new("--header") { Description = "Show only what is available without the password." };
        return new Command("info", "Show the properties of a virtual disk.") { disk, header }.Runs((arguments, _) => {
            if (arguments.GetValue(header)) {
                VirtualDiskHeader value = VirtualDisk.ReadHeader(arguments.GetRequiredValue(disk));
                options.Show(arguments, value, output => Views.WriteProperties(output,
                    ("Id", value.Id), ("Created", Views.FormatDate(value.CreatedOn)), ("Cluster size", Views.FormatSize((int)value.ClusterSize)),
                    ("Compression", value.Compression), ("Encryption", value.Encryption)));
                return;
            }

            using VirtualDisk opened = options.OpenForReading(arguments, arguments.GetRequiredValue(disk));
            VirtualDiskInfo info = opened.Info;
            options.Show(arguments, info, output => Views.WriteProperties(output,
                ("Label", info.Label), ("Owner", info.Owner), ("Location", info.Location), ("Id", info.Id),
                ("Created", Views.FormatDate(info.CreatedOn)), ("Compression", info.Compression), ("Encryption", info.Encryption),
                ("Cluster size", Views.FormatSize((int)info.ClusterSize)), ("Maximum size", Views.FormatSize(info.MaximumLength)),
                ("Used", Views.FormatSize(info.UsedSpace)), ("Free", Views.FormatSize(info.FreeSpace)),
                ("Fragmentation", info.Fragmentation.ToString("P0", System.Globalization.CultureInfo.InvariantCulture))));
        });
    }

    private Command Label() {
        Argument<string> disk = GlobalOptions.DiskArgument();
        Argument<string> label = new("label") { Description = "The new label." };
        return new Command("label", "Change the label of a virtual disk.") { disk, label }.Runs((arguments, _) => {
            using VirtualDisk opened = options.OpenForWriting(arguments, arguments.GetRequiredValue(disk));
            opened.SetLabel(arguments.GetRequiredValue(label));
            options.Confirm(arguments, opened.Info, $"The label is now '{opened.Info.Label}'.");
        });
    }

    private Command Resize() {
        Argument<string> disk = GlobalOptions.DiskArgument();
        Argument<long?> size = new("size") {
            Description = "The new maximum size. For example, 500MB or 1.5GB.",
            Arity = ArgumentArity.ExactlyOne,
            CustomParser = Inputs.ParseSize
        };

        return new Command("resize", "Change the maximum size of a virtual disk.") { disk, size }.Runs((arguments, _) => {
            using VirtualDisk opened = options.OpenForWriting(arguments, arguments.GetRequiredValue(disk));
            long maximum = EnsureValidMaximum(arguments.GetValue(size)!.Value);
            long used = opened.Info.UsedSpace;
            if (maximum < used) {
                throw new UsageException($"The disk is using {Views.FormatSize(used)} ({used} bytes), " +
                    $"so its maximum size cannot be {Views.FormatSize(maximum)}.");
            }

            opened.SetMaximumLength(maximum);
            options.Confirm(arguments, opened.Info, $"The maximum size is now {Views.FormatSize(opened.Info.MaximumLength)}.");
        });
    }

    private Command Password() {
        Argument<string> disk = GlobalOptions.DiskArgument();
        Option<FileInfo?> newPasswordFile = new("--new-password-file") { Description = "A file with the new password in the first line." };
        return new Command("password", "Change the password of an encrypted virtual disk.") { disk, newPasswordFile }.Runs((arguments, _) => {
            string path = arguments.GetRequiredValue(disk);
            if (!VirtualDisk.ReadHeader(path).IsEncrypted) {
                throw new InvalidDiskOperationException("The virtual disk is not encrypted.");
            }

            string? current = options.GetPassword(arguments, "Current password: ");
            using VirtualDisk opened = VirtualDisk.Open(path, current);
            string? replacement = arguments.GetValue(newPasswordFile) is { } file ?
                File.ReadLines(file.FullName).FirstOrDefault() :
                options.AskPassword("New password: ", true) ?? throw new UsageException("Use --new-password-file to give the new password.");

            opened.ChangePassword(current!, replacement ?? "");
            options.Confirm(arguments, new { Changed = true }, "The password was changed.");
        });
    }

    private static long EnsureValidMaximum(long maximum) {
        return maximum >= VirtualDiskOptions.MinimumMaximumLength ?
            maximum :
            throw new UsageException($"The maximum size cannot be less than {Views.FormatSize(VirtualDiskOptions.MinimumMaximumLength)}.");
    }
}
