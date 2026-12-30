namespace FileBoxer.Cli;

/// <summary>The results of the program, for scripts. They are part of the public interface, so their values must not change.</summary>
internal enum ExitCode {
    /// <summary>Everything went well.</summary>
    Success = 0,

    /// <summary>An error without a more specific code.</summary>
    Error = 1,

    /// <summary>The arguments are not valid.</summary>
    Usage = 2,

    /// <summary>A file, directory or disk does not exist.</summary>
    NotFound = 3,

    /// <summary>Something already exists, is read-only, or is in use.</summary>
    Conflict = 4,

    /// <summary>The password is missing or wrong.</summary>
    Password = 5,

    /// <summary>There is not enough space in the disk.</summary>
    DiskFull = 6,

    /// <summary>The disk is damaged, or is not a disk.</summary>
    Corrupted = 7,

    /// <summary>The user cancelled the operation.</summary>
    Cancelled = 130
}
