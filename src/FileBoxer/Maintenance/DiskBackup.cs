using System.IO.Compression;
using System.Security.Cryptography;
using FileBoxer.Storage;

namespace FileBoxer.Maintenance;

/// <summary>Creates and restores backups of disks that are not open. The password is not needed, because nothing is decrypted.</summary>
/// <seealso cref="IDiskMaintenance.Backup"/>
public static class DiskBackup {
    /// <summary>The usual extension of backup files.</summary>
    public const string FileExtension = ".fbak";

    private const byte FormatVersion = 1;
    private const int BufferSize = 128 * 1024;
    private const int CompressionQuality = 5;

    private static ReadOnlySpan<byte> MagicNumber => "FBOXBKUP"u8;

    /// <summary>Saves a compressed copy of a virtual disk that is not open for writing.</summary>
    /// <param name="disk">The path of the virtual disk.</param>
    /// <param name="destination">The path of the backup file. By convention, its extension is <see cref="FileExtension"/>.</param>
    /// <param name="overwrite">Whether an existing file is replaced.</param>
    /// <param name="progress">Receives the progress of the operation.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <exception cref="InvalidDiskFormatException">The file is not a virtual disk.</exception>
    /// <exception cref="HostFileExistsException">The file exists and <paramref name="overwrite"/> is <see langword="false"/>.</exception>
    /// <exception cref="IOException">The disk is open for writing.</exception>
    public static void Create(string disk, string destination, bool overwrite = false, IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default) {
        ArgumentException.ThrowIfNullOrEmpty(disk);
        using DiskFile file = DiskFile.Open(disk, true);
        DiskHeader.Read(file);
        Write(file, destination, overwrite, progress, cancellationToken);
    }

    /// <summary>
    /// Recreates a virtual disk from a backup. The disk only gets its final name after it was completely restored and checked.
    /// </summary>
    /// <param name="backup">The path of the backup file.</param>
    /// <param name="destination">The path of the virtual disk to create.</param>
    /// <param name="overwrite">Whether an existing file is replaced.</param>
    /// <param name="progress">Receives the progress of the operation.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <exception cref="InvalidDiskFormatException">The file is not a virtual disk backup.</exception>
    /// <exception cref="DiskCorruptedException">The backup is damaged.</exception>
    /// <exception cref="HostFileExistsException">The file exists and <paramref name="overwrite"/> is <see langword="false"/>.</exception>
    public static void Restore(string backup, string destination, bool overwrite = false, IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default) {
        ArgumentException.ThrowIfNullOrEmpty(backup);
        destination = GetDestination(destination, overwrite);

        using FileStream input = new(backup, FileMode.Open, FileAccess.Read, FileShare.Read);
        long length = ReadHeader(input, backup);
        ReplaceFile(destination, overwrite, temporary => {
            using (FileStream output = new(temporary, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None)) {
                try {
                    using ZstandardStream compressed = new(input, CompressionMode.Decompress, true);
                    byte[] hash = Copy(compressed, output, length, backup, progress, cancellationToken);
                    byte[] expected = new byte[hash.Length];
                    compressed.ReadExactly(expected);
                    if (!hash.AsSpan().SequenceEqual(expected)) {
                        throw new DiskCorruptedException($"The backup '{backup}' is damaged.");
                    }
                } catch (Exception e) when (e is EndOfStreamException or InvalidDataException) {
                    throw new DiskCorruptedException($"The backup '{backup}' is damaged.", e);
                }

                output.Flush(true);
            }

            using DiskFile file = DiskFile.Open(temporary, true);
            DiskHeader.Read(file);
        });
    }

    internal static void Write(DiskFile disk, string destination, bool overwrite, IProgress<OperationProgress>? progress,
        CancellationToken cancellationToken) {
        destination = GetDestination(destination, overwrite);
        if (string.Equals(destination, disk.Path, StringComparison.OrdinalIgnoreCase)) {
            throw new InvalidDiskOperationException("A virtual disk cannot be backed up to itself.");
        }

        ReplaceFile(destination, overwrite, temporary => {
            using FileStream output = new(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            using (BinaryWriter writer = new(output, System.Text.Encoding.UTF8, true)) {
                writer.Write(MagicNumber);
                writer.Write(FormatVersion);
                writer.Write(disk.Length);
            }

            using (ZstandardStream compressed = new(output, new ZstandardCompressionOptions { Quality = CompressionQuality }, true)) {
                using DiskFileStream input = new(disk);
                compressed.Write(Copy(input, compressed, disk.Length, disk.Path, progress, cancellationToken));
            }

            output.Flush(true);
        });
    }

    private static string GetDestination(string destination, bool overwrite) {
        ArgumentException.ThrowIfNullOrEmpty(destination);
        destination = Path.GetFullPath(destination);
        return overwrite || !File.Exists(destination) ? destination : throw new HostFileExistsException(destination);
    }

    private static void ReplaceFile(string destination, bool overwrite, Action<string> write) {
        string temporary = TemporaryFile.GetPathFor(destination);
        try {
            write(temporary);
            File.Move(temporary, destination, overwrite);
        } catch {
            TemporaryFile.TryDelete(temporary);
            throw;
        }
    }

    private static long ReadHeader(FileStream input, string backup) {
        byte[] header = new byte[MagicNumber.Length + sizeof(byte) + sizeof(long)];
        if (input.ReadAtLeast(header, header.Length, false) < header.Length ||
            !header.AsSpan(0, MagicNumber.Length).SequenceEqual(MagicNumber)) {
            throw new InvalidDiskFormatException($"'{backup}' is not a virtual disk backup.");
        }

        if (header[MagicNumber.Length] != FormatVersion) {
            throw new UnsupportedDiskVersionException($"Version {header[MagicNumber.Length]} of the backup format is not supported.");
        }

        long length = BitConverter.ToInt64(header, MagicNumber.Length + sizeof(byte));
        return length >= 0 ? length : throw new DiskCorruptedException($"The backup '{backup}' is damaged.");
    }

    /// <summary>Copies an exact number of bytes and returns their SHA-256.</summary>
    private static byte[] Copy(Stream input, Stream output, long length, string name, IProgress<OperationProgress>? progress,
        CancellationToken cancellationToken) {
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        ProgressTracker tracker = new(progress, 1, length);
        tracker.Start(name);
        byte[] buffer = new byte[BufferSize];
        for (long remaining = length; remaining > 0;) {
            cancellationToken.ThrowIfCancellationRequested();
            int count = (int)Math.Min(buffer.Length, remaining);
            input.ReadExactly(buffer, 0, count);
            hash.AppendData(buffer, 0, count);
            output.Write(buffer, 0, count);
            tracker.Advance(count);
            remaining -= count;
        }

        tracker.Complete();
        return hash.GetHashAndReset();
    }
}
