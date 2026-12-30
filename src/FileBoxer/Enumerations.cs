using System.Diagnostics.CodeAnalysis;

namespace FileBoxer;

/// <summary>
/// The size of a cluster, the smallest amount of space a file can take in a virtual disk. The numeric value is the size in bytes.
/// </summary>
/// <remarks>Small clusters waste less space with many small files. Large clusters reduce fragmentation.</remarks>
[SuppressMessage("Design", "CA1008", Justification = "Zero is not a valid cluster size.")]
public enum ClusterSize {
    /// <summary>512 bytes.</summary>
    ExtraSmall = 512,

    /// <summary>1 KiB.</summary>
    Small = 1024,

    /// <summary>2 KiB.</summary>
    Medium = 2048,

    /// <summary>4 KiB. A good choice for most disks.</summary>
    Default = 4096,

    /// <summary>8 KiB.</summary>
    Large = 8192,

    /// <summary>16 KiB.</summary>
    ExtraLarge = 16384,

    /// <summary>32 KiB, the cluster size commonly used by FAT32.</summary>
    Fat32 = 32768
}

/// <summary>The algorithm that compresses the contents of a virtual disk.</summary>
public enum CompressionType {
    /// <summary>Contents are not compressed.</summary>
    None = 0,

    /// <summary>Zstandard: very fast, with good ratios. The recommended choice.</summary>
    Zstandard = 1,

    /// <summary>Brotli: slower, usually with better ratios on text.</summary>
    Brotli = 2
}

/// <summary>
/// The algorithm that encrypts the contents of a virtual disk. Both algorithms are authenticated, so tampering is detected.
/// </summary>
public enum EncryptionType {
    /// <summary>Contents are not encrypted.</summary>
    None = 0,

    /// <summary>AES-256 in Galois/Counter Mode. The recommended choice, hardware-accelerated on most computers.</summary>
    Aes256Gcm = 1,

    /// <summary>ChaCha20-Poly1305. Faster on devices without AES hardware support.</summary>
    ChaCha20Poly1305 = 2
}

/// <summary>The attributes of a file or directory.</summary>
[Flags]
public enum EntryAttributes {
    /// <summary>A normal entry.</summary>
    None = 0,

    /// <summary>The entry cannot be deleted or overwritten unless the operation is forced.</summary>
    ReadOnly = 1,

    /// <summary>The entry is left out of listings and searches by default.</summary>
    Hidden = 2
}

/// <summary>The kind of an entry.</summary>
public enum EntryKind {
    /// <summary>A file.</summary>
    File,

    /// <summary>A directory.</summary>
    Directory
}
