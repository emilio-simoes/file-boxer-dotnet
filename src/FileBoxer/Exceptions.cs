namespace FileBoxer;

/// <summary>
/// The base class for every error reported by a virtual disk. Errors from the host file system, such as a missing disk file,
/// are reported with the standard .NET exceptions.
/// </summary>
/// <param name="message">A description of the error.</param>
/// <param name="innerException">The error that caused this one, if any.</param>
public class VirtualDiskException(string message, Exception? innerException = null) : IOException(message, innerException);

/// <summary>The file is not a virtual disk, or not a virtual disk backup.</summary>
/// <param name="message">A description of the error.</param>
public sealed class InvalidDiskFormatException(string message) : VirtualDiskException(message);

/// <summary>The virtual disk was created by an incompatible version of FileBoxer.</summary>
/// <param name="message">A description of the error.</param>
public sealed class UnsupportedDiskVersionException(string message) : VirtualDiskException(message);

/// <summary>The contents of the virtual disk are damaged or were tampered with.</summary>
/// <param name="message">A description of the error.</param>
/// <param name="innerException">The error that caused this one, if any.</param>
public sealed class DiskCorruptedException(string message, Exception? innerException = null) :
    VirtualDiskException(message, innerException);

/// <summary>The virtual disk is encrypted and the password is missing or wrong.</summary>
/// <param name="message">A description of the error.</param>
/// <param name="passwordMissing">Whether no password was provided.</param>
public sealed class InvalidPasswordException(string message, bool passwordMissing) : VirtualDiskException(message) {
    /// <summary>Gets a value indicating whether no password was provided, as opposed to a wrong one.</summary>
    public bool PasswordMissing { get; } = passwordMissing;
}

/// <summary>The maximum size of the virtual disk would be exceeded.</summary>
/// <param name="maximumLength">The maximum size of the virtual disk, in bytes.</param>
public sealed class DiskFullException(long maximumLength) :
    VirtualDiskException($"The virtual disk is full. Its maximum size is {maximumLength} bytes.") {
    /// <summary>Gets the maximum size of the virtual disk, in bytes.</summary>
    public long MaximumLength { get; } = maximumLength;
}

/// <summary>The path is not valid inside a virtual disk.</summary>
/// <param name="path">The invalid path.</param>
/// <param name="reason">Why the path is invalid.</param>
public sealed class InvalidEntryPathException(string path, string reason) : VirtualDiskException($"Invalid path '{path}': {reason}.") {
    /// <summary>Gets the invalid path.</summary>
    public string Path { get; } = path;
}

/// <summary>The file or directory does not exist in the virtual disk.</summary>
/// <param name="path">The path that was not found.</param>
/// <param name="message">A description of the error, or <see langword="null"/> for the default one.</param>
public sealed class EntryNotFoundException(DiskPath path, string? message = null) :
    VirtualDiskException(message ?? $"'{path}' does not exist in the virtual disk.") {
    /// <summary>Gets the path that was not found.</summary>
    public DiskPath Path { get; } = path;
}

/// <summary>A file or directory already exists at the destination.</summary>
/// <param name="path">The path that is already in use.</param>
public sealed class EntryAlreadyExistsException(DiskPath path) : VirtualDiskException($"'{path}' already exists in the virtual disk.") {
    /// <summary>Gets the path that is already in use.</summary>
    public DiskPath Path { get; } = path;
}

/// <summary>A read-only file or directory would be deleted or overwritten.</summary>
/// <param name="path">The path of the read-only entry.</param>
public sealed class ReadOnlyEntryException(DiskPath path) : VirtualDiskException($"'{path}' is read-only.") {
    /// <summary>Gets the path of the read-only entry.</summary>
    public DiskPath Path { get; } = path;
}

/// <summary>The operation is not allowed, for example moving a directory into itself.</summary>
/// <param name="message">A description of the error.</param>
public sealed class InvalidDiskOperationException(string message) : VirtualDiskException(message);

/// <summary>A file of the host computer already exists and replacing it was not allowed.</summary>
/// <remarks>This is about files outside of virtual disks. See <see cref="EntryAlreadyExistsException"/> for the ones inside.</remarks>
/// <param name="path">The path of the existing file.</param>
public sealed class HostFileExistsException(string path) : IOException($"The file '{path}' already exists.") {
    /// <summary>Gets the path of the existing file.</summary>
    public string Path { get; } = path;
}
