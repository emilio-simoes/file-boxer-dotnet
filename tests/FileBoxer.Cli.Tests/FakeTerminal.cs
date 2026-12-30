using System.Text;

namespace FileBoxer.Cli.Tests;

internal sealed class FakeTerminal : ITerminal {
    public StringWriter OutputText { get; } = new();

    public StringWriter ErrorText { get; } = new();

    public MemoryStream BinaryOutput { get; } = new();

    public byte[] Input { get; set; } = [];

    public Queue<string> Answers { get; } = [];

    public Dictionary<string, string> Variables { get; } = [];

    public TextWriter Output => OutputText;

    public TextWriter Error => ErrorText;

    public bool CanAsk => Answers.Count > 0;

    public bool CanShowProgress { get; set; }

    public Stream OpenInput() {
        return new MemoryStream(Input);
    }

    public Stream OpenOutput() {
        return BinaryOutput;
    }

    public string AskPassword(string question) {
        return Answers.Dequeue();
    }

    public string? GetVariable(string name) {
        return Variables.GetValueOrDefault(name);
    }

    public string BinaryText => Encoding.UTF8.GetString(BinaryOutput.ToArray());
}
