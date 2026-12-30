using FileBoxer.Security;

namespace FileBoxer;

/// <summary>The options for creating a virtual disk.</summary>
public sealed record VirtualDiskOptions {
    /// <summary>The default maximum length of a disk: 2 GiB.</summary>
    public const long DefaultMaximumLength = 2L * 1024 * 1024 * 1024;

    /// <summary>The smallest maximum length a disk can have: 64 KiB.</summary>
    public const long MinimumMaximumLength = 64 * 1024;

    /// <summary>
    /// Gets the label of the disk. When it is <see langword="null"/>, the name of the disk file without the extension is used.
    /// </summary>
    public string? Label { get; init; }

    /// <summary>Gets the owner of the disk. New files and directories also get this owner.</summary>
    public string Owner { get; init; } = "";

    /// <summary>Gets the cluster size.</summary>
    public ClusterSize ClusterSize { get; init; } = ClusterSize.Default;

    /// <summary>Gets the algorithm that compresses the contents.</summary>
    public CompressionType Compression { get; init; } = CompressionType.None;

    /// <summary>
    /// Gets the algorithm that encrypts the contents, including the names of files and directories. It requires a <see cref="Password"/>.
    /// </summary>
    public EncryptionType Encryption { get; init; } = EncryptionType.None;

    /// <summary>
    /// Gets the password, required when <see cref="Encryption"/> is used. The contents cannot be recovered without it.
    /// </summary>
    public string? Password { get; init; }

    /// <summary>
    /// Gets how many PBKDF2-HMAC-SHA512 iterations turn the password into a key. More iterations make guessing the password slower,
    /// and opening the disk too. The minimum is 210,000 and the default is 600,000.
    /// </summary>
    public int KeyDerivationIterations { get; init; } = KeySlot.DefaultIterations;

    /// <summary>
    /// Gets the maximum length of the disk file, in bytes. Space is only taken as files are added. The default is 2 GiB.
    /// </summary>
    public long MaximumLength { get; init; } = DefaultMaximumLength;

    /// <summary>Gets a value indicating whether an existing file is replaced.</summary>
    public bool Overwrite { get; init; }

    /// <summary>Gets the clock that provides the dates of the entries. Mainly useful for tests.</summary>
    public TimeProvider TimeProvider { get; init; } = TimeProvider.System;

    /// <summary>Returns a description that leaves the password out.</summary>
    /// <returns>A short description of the options.</returns>
    public override string ToString() {
        return $"{nameof(VirtualDiskOptions)} {{ {nameof(Label)} = {Label}, {nameof(Compression)} = {Compression}, " +
            $"{nameof(Encryption)} = {Encryption} }}";
    }

    internal void Validate() {
        if (!Enum.IsDefined(ClusterSize) || !Enum.IsDefined(Compression) || !Enum.IsDefined(Encryption)) {
            throw new ArgumentException("The cluster size, compression or encryption is not valid.");
        }

        if (Encryption != EncryptionType.None && string.IsNullOrEmpty(Password)) {
            throw new InvalidPasswordException("An encrypted virtual disk needs a password.", true);
        }

        if (Encryption == EncryptionType.None && !string.IsNullOrEmpty(Password)) {
            throw new ArgumentException("A password was provided, but the virtual disk is not encrypted.");
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(KeyDerivationIterations, KeySlot.MinimumIterations);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(KeyDerivationIterations, KeySlot.MaximumIterations);
        ArgumentOutOfRangeException.ThrowIfLessThan(MaximumLength, MinimumMaximumLength);
    }
}
