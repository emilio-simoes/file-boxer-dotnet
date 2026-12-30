using FileBoxer.Cli;
using FileBoxer.Shell;

return await new CommandLineApplication(new SystemTerminal(), FileAssociation.Current).RunAsync(args);
