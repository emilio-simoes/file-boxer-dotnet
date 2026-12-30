namespace FileBoxer.Cli;

/// <summary>The connection between the program and whoever is running it.</summary>
internal interface ITerminal {
    /// <summary>Gets the writer for results.</summary>
    TextWriter Output { get; }

    /// <summary>Gets the writer for errors, questions and progress.</summary>
    TextWriter Error { get; }

    /// <summary>Gets a value indicating whether a person can answer questions.</summary>
    bool CanAsk { get; }

    /// <summary>Gets a value indicating whether a person can see the progress of an operation.</summary>
    bool CanShowProgress { get; }

    /// <summary>Opens the standard input as binary data.</summary>
    Stream OpenInput();

    /// <summary>Opens the standard output as binary data.</summary>
    Stream OpenOutput();

    /// <summary>Asks for a password without showing it.</summary>
    string AskPassword(string question);

    /// <summary>Gets the value of an environment variable.</summary>
    string? GetVariable(string name);
}
