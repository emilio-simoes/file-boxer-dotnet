using System.Text;

namespace FileBoxer.FileSystem;

/// <summary>Shortcuts to read and write small files.</summary>
public static class VirtualFileSystemExtensions {
    /// <summary>Reads a whole file into memory.</summary>
    /// <param name="fileSystem">The file system.</param>
    /// <param name="path">The path of the file.</param>
    /// <returns>The contents of the file.</returns>
    /// <exception cref="EntryNotFoundException">There is no file at the path.</exception>
    public static byte[] ReadAllBytes(this IVirtualFileSystem fileSystem, DiskPath path) {
        ArgumentNullException.ThrowIfNull(fileSystem);
        using Stream stream = fileSystem.OpenRead(path);
        byte[] result = new byte[stream.Length];
        stream.ReadExactly(result);
        return result;
    }

    /// <summary>Reads a whole text file into memory. The encoding is detected, with UTF-8 as the default.</summary>
    /// <param name="fileSystem">The file system.</param>
    /// <param name="path">The path of the file.</param>
    /// <returns>The text of the file.</returns>
    /// <exception cref="EntryNotFoundException">There is no file at the path.</exception>
    public static string ReadAllText(this IVirtualFileSystem fileSystem, DiskPath path) {
        ArgumentNullException.ThrowIfNull(fileSystem);
        using StreamReader reader = new(fileSystem.OpenRead(path));
        return reader.ReadToEnd();
    }

    /// <summary>Creates a file, or replaces its contents. See <see cref="IVirtualFileSystem.WriteFile"/>.</summary>
    /// <param name="fileSystem">The file system.</param>
    /// <param name="path">The path of the file.</param>
    /// <param name="content">The new contents.</param>
    /// <param name="overwrite">Whether an existing file is replaced.</param>
    /// <returns>The file.</returns>
    public static FileEntry WriteAllBytes(this IVirtualFileSystem fileSystem, DiskPath path, byte[] content, bool overwrite = false) {
        ArgumentNullException.ThrowIfNull(fileSystem);
        using MemoryStream stream = new(content, false);
        return fileSystem.WriteFile(path, stream, overwrite);
    }

    /// <summary>Creates a UTF-8 text file, or replaces its contents. See <see cref="IVirtualFileSystem.WriteFile"/>.</summary>
    /// <param name="fileSystem">The file system.</param>
    /// <param name="path">The path of the file.</param>
    /// <param name="content">The new text.</param>
    /// <param name="overwrite">Whether an existing file is replaced.</param>
    /// <returns>The file.</returns>
    public static FileEntry WriteAllText(this IVirtualFileSystem fileSystem, DiskPath path, string content, bool overwrite = false) {
        return fileSystem.WriteAllBytes(path, Encoding.UTF8.GetBytes(content), overwrite);
    }
}
