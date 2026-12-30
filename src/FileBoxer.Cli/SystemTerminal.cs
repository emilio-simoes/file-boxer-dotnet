using System.Text;

namespace FileBoxer.Cli;

/// <summary>The real console.</summary>
internal sealed class SystemTerminal : ITerminal {
    public TextWriter Output => Console.Out;

    public TextWriter Error => Console.Error;

    public bool CanAsk => !Console.IsInputRedirected && !Console.IsErrorRedirected;

    public bool CanShowProgress => !Console.IsErrorRedirected;

    public Stream OpenInput() {
        return Console.OpenStandardInput();
    }

    public Stream OpenOutput() {
        return Console.OpenStandardOutput();
    }

    public string AskPassword(string question) {
        Error.Write(question);
        StringBuilder password = new();
        while (true) {
            ConsoleKeyInfo key = Console.ReadKey(true);
            switch (key.Key) {
                case ConsoleKey.Enter:
                    Error.WriteLine();
                    return password.ToString();
                case ConsoleKey.Backspace:
                    password.Length = Math.Max(0, password.Length - 1);
                    break;
                default:
                    if (!char.IsControl(key.KeyChar)) {
                        password.Append(key.KeyChar);
                    }

                    break;
            }
        }
    }

    public string? GetVariable(string name) {
        return Environment.GetEnvironmentVariable(name);
    }
}
