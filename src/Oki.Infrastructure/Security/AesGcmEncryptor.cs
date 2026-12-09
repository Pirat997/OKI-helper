using System.Security.Cryptography;
using System.Text;
using Oki.Application;

namespace Oki.Infrastructure.Security;

// Format: "<version>:" + base64(nonce[12] | tag[16] | ciphertext). The version prefix identifies the key,
// so a future key rotation can decrypt old values with the old key and re-encrypt with the new one.
public sealed class AesGcmEncryptor : IEncryptor
{
    private const string Version = "v1";
    private const int NonceSize = 12, TagSize = 16;
    private readonly byte[] _key;

    public AesGcmEncryptor(string? base64Key)
    {
        if (string.IsNullOrWhiteSpace(base64Key))
            throw new InvalidOperationException("Encryption:Key is not configured (env Encryption__Key, base64 of 32 random bytes).");
        try { _key = Convert.FromBase64String(base64Key); }
        catch (FormatException) { throw new InvalidOperationException("Encryption:Key must be base64."); }
        if (_key.Length != 32) throw new InvalidOperationException("Encryption:Key must decode to exactly 32 bytes (AES-256).");
    }

    public string Encrypt(string plaintext)
    {
        var data = Encoding.UTF8.GetBytes(plaintext);
        var buffer = new byte[NonceSize + TagSize + data.Length];
        var nonce = buffer.AsSpan(0, NonceSize);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(_key, TagSize);
        aes.Encrypt(nonce, data, buffer.AsSpan(NonceSize + TagSize), buffer.AsSpan(NonceSize, TagSize), Encoding.ASCII.GetBytes(Version));
        return $"{Version}:{Convert.ToBase64String(buffer)}";
    }

    public string Decrypt(string ciphertext)
    {
        var sep = ciphertext.IndexOf(':');
        if (sep < 0 || ciphertext[..sep] != Version) throw new CryptographicException("Unknown encryption key version.");
        var buffer = Convert.FromBase64String(ciphertext[(sep + 1)..]);
        if (buffer.Length < NonceSize + TagSize) throw new CryptographicException("Ciphertext too short.");
        var data = new byte[buffer.Length - NonceSize - TagSize];
        using var aes = new AesGcm(_key, TagSize);
        aes.Decrypt(buffer.AsSpan(0, NonceSize), buffer.AsSpan(NonceSize + TagSize), buffer.AsSpan(NonceSize, TagSize), data, Encoding.ASCII.GetBytes(Version));
        return Encoding.UTF8.GetString(data);
    }
}
