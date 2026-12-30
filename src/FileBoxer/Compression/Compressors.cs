using System.IO.Compression;

namespace FileBoxer.Compression;

/// <summary>Creates the compressor for each <see cref="CompressionType"/>. New algorithms only need an entry here.</summary>
internal static class Compressors {
    public static ICompressor? Create(CompressionType type) {
        return type switch {
            CompressionType.None      => null,
            CompressionType.Zstandard => new ZstandardCompressor(),
            CompressionType.Brotli    => new BrotliCompressor(),
            _                         => throw new UnsupportedDiskVersionException($"Unknown compression algorithm: {(int)type}.")
        };
    }

    private sealed class ZstandardCompressor : ICompressor {
        private const int Quality = 5;

        // Zero lets the library choose the window that fits the block.
        private const int AutomaticWindow = 0;

        public bool TryCompress(ReadOnlySpan<byte> source, Span<byte> destination, out int bytesWritten) {
            return ZstandardEncoder.TryCompress(source, destination, out bytesWritten, Quality, AutomaticWindow);
        }

        public bool TryDecompress(ReadOnlySpan<byte> source, Span<byte> destination, out int bytesWritten) {
            return ZstandardDecoder.TryDecompress(source, destination, out bytesWritten);
        }
    }

    private sealed class BrotliCompressor : ICompressor {
        private const int Quality = 6;
        private const int WindowBits = 18;

        public bool TryCompress(ReadOnlySpan<byte> source, Span<byte> destination, out int bytesWritten) {
            return BrotliEncoder.TryCompress(source, destination, out bytesWritten, Quality, WindowBits);
        }

        public bool TryDecompress(ReadOnlySpan<byte> source, Span<byte> destination, out int bytesWritten) {
            return BrotliDecoder.TryDecompress(source, destination, out bytesWritten);
        }
    }
}
