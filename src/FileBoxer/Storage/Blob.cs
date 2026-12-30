namespace FileBoxer.Storage;

/// <summary>
/// Stored contents. Blobs never change after being written, so copies of a file can share the same one.
/// </summary>
/// <remarks>Two blobs are equal if they have the same salt, which is random and never reused.</remarks>
internal sealed class Blob(byte[] salt, long length, long storedLength, bool isCompressed, IReadOnlyList<Extent> extents) :
    IEquatable<Blob> {
    public const int SaltSize = 32;

    /// <summary>Gets the random value that makes the encryption key of the blob unique.</summary>
    public byte[] Salt { get; } = salt;

    /// <summary>Gets the length of the original contents.</summary>
    public long Length { get; } = length;

    /// <summary>Gets the length of the stored contents, before rounding up to whole clusters.</summary>
    public long StoredLength { get; } = storedLength;

    /// <summary>Gets whether compression made at least one block smaller.</summary>
    public bool IsCompressed { get; } = isCompressed;

    public IReadOnlyList<Extent> Extents { get; internal set; } = extents;

    public long ClusterCount => Extents.Sum(extent => extent.Count);

    public bool Equals(Blob? other) {
        return other is not null && Salt.AsSpan().SequenceEqual(other.Salt);
    }

    public override bool Equals(object? obj) {
        return Equals(obj as Blob);
    }

    public override int GetHashCode() {
        return BitConverter.ToInt32(Salt);
    }
}
