namespace FileBoxer.Cli;

/// <summary>The arguments are valid on their own, but not together.</summary>
internal sealed class UsageException(string message) : Exception(message);
