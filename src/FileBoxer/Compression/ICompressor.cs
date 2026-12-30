namespace FileBoxer.Compression;

/// <summary>Compresses and decompresses independent blocks of data.</summary>
internal interface ICompressor {
    /// <summary>Compresses a block. Returns false if the result does not fit the destination, which means it is not worth it.</summary>
    bool TryCompress(ReadOnlySpan<byte> source, Span<byte> destination, out int bytesWritten);

    /// <summary>Decompresses a block. Returns false if the data is invalid or does not fit the destination.</summary>
    bool TryDecompress(ReadOnlySpan<byte> source, Span<byte> destination, out int bytesWritten);
}
