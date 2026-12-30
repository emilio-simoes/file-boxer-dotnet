using System.Security.Cryptography;
using System.Text;

namespace FileBoxer.Security;

/// <summary>
/// The master key of a disk, encrypted with a key derived from the password. Changing the password only rewrites the slot,
/// not the contents of the disk.
/// </summary>
internal sealed record KeySlot(int Iterations, byte[] Salt, byte[] Nonce, byte[] WrappedKey, byte[] Tag) {
    public const int SaltSize = 32;
    public const int NonceSize = 12;
    public const int TagSize = 16;
    public const int DefaultIterations = 600_000;
    public const int MinimumIterations = 210_000;

    // An attacker could otherwise craft a disk that takes hours to open.
    public const int MaximumIterations = 20_000_000;

    public static KeySlot Create(byte[] masterKey, string password, int iterations, ReadOnlySpan<byte> associatedData) {
        byte[] salt = RandomNumberGenerator.GetBytes(SaltSize);
        byte[] nonce = RandomNumberGenerator.GetBytes(NonceSize);
        byte[] wrapped = new byte[AeadProtectorFactory.KeySize];
        byte[] tag = new byte[TagSize];
        byte[] key = DeriveKey(password, salt, iterations);
        try {
            using AesGcm cipher = new(key, TagSize);
            cipher.Encrypt(nonce, masterKey, wrapped, tag, associatedData);
        } finally {
            CryptographicOperations.ZeroMemory(key);
        }

        return new KeySlot(iterations, salt, nonce, wrapped, tag);
    }

    public byte[] Unwrap(string? password, ReadOnlySpan<byte> associatedData) {
        if (string.IsNullOrEmpty(password)) {
            throw new InvalidPasswordException("The virtual disk is encrypted and needs a password.", true);
        }

        if (Iterations is < 1 or > MaximumIterations) {
            throw new DiskCorruptedException("The key information of the virtual disk is damaged.");
        }

        byte[] masterKey = new byte[AeadProtectorFactory.KeySize];
        byte[] key = DeriveKey(password, Salt, Iterations);
        try {
            using AesGcm cipher = new(key, TagSize);
            cipher.Decrypt(Nonce, WrappedKey, Tag, masterKey, associatedData);
            return masterKey;
        } catch (AuthenticationTagMismatchException) {
            throw new InvalidPasswordException("The password is incorrect.", false);
        } finally {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    private static byte[] DeriveKey(string password, byte[] salt, int iterations) {
        // The same accented password can be typed as different code points, depending on the platform.
        byte[] bytes = Encoding.UTF8.GetBytes(password.Normalize(NormalizationForm.FormC));
        try {
            return Rfc2898DeriveBytes.Pbkdf2(bytes, salt, iterations, HashAlgorithmName.SHA512, AeadProtectorFactory.KeySize);
        } finally {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }
}
