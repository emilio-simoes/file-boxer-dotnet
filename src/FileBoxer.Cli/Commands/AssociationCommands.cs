using System.CommandLine;
using FileBoxer.Shell;

namespace FileBoxer.Cli.Commands;

/// <summary>The commands that integrate the desktop application with the operating system.</summary>
internal sealed class AssociationCommands(GlobalOptions options, IFileAssociation association) : ICommandGroup {
    public IEnumerable<Command> Create() {
        yield return Associate();
        yield return Dissociate();
    }

    private Command Associate() {
        Argument<FileInfo> application = new("application") { Description = "The path of the FileBoxer desktop application." };
        return new Command("associate", "Open virtual disks with the desktop application when they are double-clicked.") { application }
            .Runs((arguments, _) => {
                FileInfo file = arguments.GetRequiredValue(application);
                if (!file.Exists) {
                    throw new FileNotFoundException($"'{file.FullName}' does not exist.");
                }

                association.Associate(file.FullName);
                options.Confirm(arguments, new { association.IsAssociated }, "Virtual disks are now opened with the desktop application.");
            });
    }

    private Command Dissociate() {
        return new Command("dissociate", "Undo the 'associate' command.").Runs((arguments, _) => {
            association.Dissociate();
            options.Confirm(arguments, new { association.IsAssociated }, "The association was removed.");
        });
    }
}
