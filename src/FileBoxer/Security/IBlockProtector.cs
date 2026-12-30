namespace FileBoxer.Security;

/// <summary>Protects the blocks of one blob against corruption and, when encryption is used, against reading and tampering.</summary>
internal interface IBlockProtector : IDisposable {
    /// <summary>Gets the number of extra bytes stored with each block.</summary>
    int TagSize { get; }

    /// <summary>Protects a block. The index and the associated data are verified, but not stored.</summary>
    void Protect(long index, ReadOnlySpan<byte> associatedData, ReadOnlySpan<byte> source, Span<byte> destination, Span<byte> tag);

    /// <summary>Verifies and recovers a block. Returns false if the block is not exactly what was written.</summary>
    bool TryUnprotect(long index, ReadOnlySpan<byte> associatedData, ReadOnlySpan<byte> source, ReadOnlySpan<byte> tag,
        Span<byte> destination);
}

/// <summary>Creates the protector for each blob.</summary>
internal interface IBlockProtectorFactory : IDisposable {
    /// <summary>Creates a protector for the blob with the given random salt.</summary>
    IBlockProtector Create(ReadOnlySpan<byte> salt);
}
