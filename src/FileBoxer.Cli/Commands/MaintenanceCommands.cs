using System.CommandLine;
using FileBoxer.Maintenance;

namespace FileBoxer.Cli.Commands;

/// <summary>The commands that keep a disk healthy.</summary>
internal sealed class MaintenanceCommands(GlobalOptions options) : ICommandGroup {
    public IEnumerable<Command> Create() {
        yield return Defragment();
        yield return Format();
        yield return Verify();
        yield return Backup();
        yield return Restore();
    }

    private Command Defragment() {
        Argument<string> disk = GlobalOptions.DiskArgument();
        return new Command("defrag", "Store each file in one piece and remove the unused space.") { disk }
            .Runs((arguments, cancellationToken) => {
                using VirtualDisk opened = options.OpenForWriting(arguments, arguments.GetRequiredValue(disk));
                long before = opened.Info.Length;
                using (ProgressLine progress = options.CreateProgress(arguments)) {
                    opened.Maintenance.Defragment(progress, cancellationToken);
                }

                long after = opened.Info.Length;
                options.Confirm(arguments, new { LengthBefore = before, LengthAfter = after },
                    $"Defragmented. The size went from {Views.FormatSize(before)} to {Views.FormatSize(after)}.");
            });
    }

    private Command Format() {
        Argument<string> disk = GlobalOptions.DiskArgument();
        Option<bool> force = new("--force", "-f") { Description = "Confirm that everything can be deleted." };
        return new Command("format", "Permanently delete everything in a virtual disk.") { disk, force }.Runs((arguments, _) => {
            if (!arguments.GetValue(force)) {
                throw new UsageException("This deletes everything in the disk. Use --force to confirm it.");
            }

            using VirtualDisk opened = options.OpenForWriting(arguments, arguments.GetRequiredValue(disk));
            opened.Maintenance.Format();
            options.Confirm(arguments, opened.Info, "The disk is now empty.");
        });
    }

    private Command Verify() {
        Argument<string> disk = GlobalOptions.DiskArgument();
        return new Command("verify", "Check that no file is damaged.") { disk }.Runs((arguments, cancellationToken) => {
            using VirtualDisk opened = options.OpenForReading(arguments, arguments.GetRequiredValue(disk));
            VerificationResult result;
            using (ProgressLine progress = options.CreateProgress(arguments)) {
                result = opened.Maintenance.Verify(progress, cancellationToken);
            }

            options.Confirm(arguments,
                new { result.IsHealthy, result.CheckedFiles, DamagedFiles = result.DamagedFiles.Select(path => path.Value) },
                $"Checked {result.CheckedFiles} files. Damaged: {result.DamagedFiles.Count}.");
            foreach (DiskPath path in result.DamagedFiles) {
                options.Terminal.Error.WriteLine($"fbox: {path} is damaged.");
            }

            return result.IsHealthy ? ExitCode.Success : ExitCode.Corrupted;
        });
    }

    private Command Backup() {
        Argument<string> disk = GlobalOptions.DiskArgument();
        Argument<string> target = new("backup") { Description = $"The backup file to create, usually with the extension {DiskBackup.FileExtension}." };
        Option<bool> overwrite = new("--overwrite") { Description = "Replace the backup file if it exists." };
        return new Command("backup", "Save a compressed copy of a virtual disk. It does not need the password.") { disk, target, overwrite }
            .Runs((arguments, cancellationToken) => {
                string path = arguments.GetRequiredValue(target);
                using (ProgressLine progress = options.CreateProgress(arguments)) {
                    DiskBackup.Create(arguments.GetRequiredValue(disk), path, arguments.GetValue(overwrite), progress, cancellationToken);
                }

                options.Confirm(arguments, new { Backup = Path.GetFullPath(path), new FileInfo(path).Length }, $"Created '{path}'.");
            });
    }

    private Command Restore() {
        Argument<string> backup = new("backup") { Description = "The backup file." };
        Argument<string> disk = new("disk") { Description = "The path of the virtual disk to create." };
        Option<bool> overwrite = new("--overwrite") { Description = "Replace the virtual disk if it exists." };
        return new Command("restore", "Recreate a virtual disk from a backup.") { backup, disk, overwrite }
            .Runs((arguments, cancellationToken) => {
                string path = arguments.GetRequiredValue(disk);
                using (ProgressLine progress = options.CreateProgress(arguments)) {
                    DiskBackup.Restore(arguments.GetRequiredValue(backup), path, arguments.GetValue(overwrite), progress, cancellationToken);
                }

                options.Confirm(arguments, new { Disk = Path.GetFullPath(path) }, $"Restored '{path}'.");
            });
    }
}
