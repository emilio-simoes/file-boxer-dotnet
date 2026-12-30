using System.Buffers.Binary;
using System.Security.Cryptography;

namespace FileBoxer.Security;

/// <summary>
/// Encrypts blobs with an authenticated algorithm. Every blob has its own key, derived from the master key of the disk and the
/// random salt of the blob, so the block index can safely be used as the nonce.
/// </summary>
internal sealed class AeadProtectorFactory(EncryptionType encryption, byte[] masterKey) : IBlockProtectorFactory {
    public const int KeySize = 32;
    private const int NonceSize = 12;
    private const int AuthenticationTagSize = 16;

    public IBlockProtector Create(ReadOnlySpan<byte> salt) {
        Span<byte> key = stackalloc byte[KeySize];
        try {
            HKDF.DeriveKey(HashAlgorithmName.SHA256, masterKey, key, salt, "FileBoxer blob v1"u8);
            return encryption switch {
                EncryptionType.Aes256Gcm        => new AesProtector(key),
                EncryptionType.ChaCha20Poly1305 => new ChaChaProtector(key),
                _ => throw new UnsupportedDiskVersionException($"Unknown encryption algorithm: {(int)encryption}.")
            };
        } finally {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    public void Dispose() {
        CryptographicOperations.ZeroMemory(masterKey);
    }

    private static void WriteNonce(long index, Span<byte> nonce) {
        nonce.Clear();
        BinaryPrimitives.WriteInt64BigEndian(nonce[(NonceSize - sizeof(long))..], index);
    }

    private sealed class AesProtector(ReadOnlySpan<byte> key) : IBlockProtector {
        private readonly AesGcm _cipher = new(key, AuthenticationTagSize);

        public int TagSize => AuthenticationTagSize;

        public void Protect(long index, ReadOnlySpan<byte> associatedData, ReadOnlySpan<byte> source, Span<byte> destination,
            Span<byte> tag) {
            Span<byte> nonce = stackalloc byte[NonceSize];
            WriteNonce(index, nonce);
            _cipher.Encrypt(nonce, source, destination, tag, associatedData);
        }

        public bool TryUnprotect(long index, ReadOnlySpan<byte> associatedData, ReadOnlySpan<byte> source, ReadOnlySpan<byte> tag,
            Span<byte> destination) {
            Span<byte> nonce = stackalloc byte[NonceSize];
            WriteNonce(index, nonce);
            try {
                _cipher.Decrypt(nonce, source, tag, destination, associatedData);
                return true;
            } catch (AuthenticationTagMismatchException) {
                return false;
            }
        }

        public void Dispose() {
            _cipher.Dispose();
        }
    }

    private sealed class ChaChaProtector(ReadOnlySpan<byte> key) : IBlockProtector {
        private readonly ChaCha20Poly1305 _cipher = new(key);

        public int TagSize => AuthenticationTagSize;

        public void Protect(long index, ReadOnlySpan<byte> associatedData, ReadOnlySpan<byte> source, Span<byte> destination,
            Span<byte> tag) {
            Span<byte> nonce = stackalloc byte[NonceSize];
            WriteNonce(index, nonce);
            _cipher.Encrypt(nonce, source, destination, tag, associatedData);
        }

        public bool TryUnprotect(long index, ReadOnlySpan<byte> associatedData, ReadOnlySpan<byte> source, ReadOnlySpan<byte> tag,
            Span<byte> destination) {
            Span<byte> nonce = stackalloc byte[NonceSize];
            WriteNonce(index, nonce);
            try {
                _cipher.Decrypt(nonce, source, tag, destination, associatedData);
                return true;
            } catch (AuthenticationTagMismatchException) {
                return false;
            }
        }

        public void Dispose() {
            _cipher.Dispose();
        }
    }
}
