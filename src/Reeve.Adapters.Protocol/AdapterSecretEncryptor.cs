using System.Security.Cryptography;
using System.Text;
using Geralt;
using ChaCha20Poly1305 = Geralt.ChaCha20Poly1305;

namespace Reeve.Adapters.Protocol;

/// <summary>
/// Seals a secret to an adapter's public key so that only that adapter process can read it. The adapter creates a key
/// pair with the parameterless constructor and publishes <see cref="PublicKeyHex"/>; the sender seals with
/// <see cref="Encrypt"/>, and the adapter opens the result with <see cref="Decrypt"/>.
/// </summary>
/// <remarks>
/// A key pair is an X-Wing key pair, the hybrid post-quantum KEM that combines ML-KEM-768 with X25519. A sealed secret is
/// the hex of the X-Wing ciphertext, a ChaCha20-Poly1305 nonce and the ChaCha20-Poly1305 ciphertext of the UTF-8
/// plaintext under the encapsulated key. <see cref="Encrypt"/> still seals to a 32-byte X25519 key, the key of an
/// adapter built against Reeve SDK 1.8 or earlier, in the format that adapter reads; the next major version of the SDK
/// removes that path. A key of any other size is refused with an <see cref="ArgumentException"/>.
/// </remarks>
public class AdapterSecretEncryptor : IAdapterSecretEncryptor
{
    private const int LegacyX25519PublicKeySize = 32;
    private const int LegacyX25519PrivateKeySize = 32;
    private const int LegacyX25519SharedKeySize = 32;

    private static readonly int MinimumSealedLength =
        XWing.CiphertextSize + ChaCha20Poly1305.NonceSize + ChaCha20Poly1305.TagSize;

    private readonly byte[]? _privateKey;

    /// <summary>The public key, as hex, that a sender seals to.</summary>
    public string PublicKeyHex { get; }

    /// <summary>Creates a fresh X-Wing key pair that can open what is sealed to <see cref="PublicKeyHex"/>.</summary>
    public AdapterSecretEncryptor()
    {
        var publicKey = new byte[XWing.PublicKeySize];
        _privateKey = new byte[XWing.PrivateKeySize];
        XWing.GenerateKeyPair(publicKey, _privateKey);
        PublicKeyHex = ToHex(publicKey);
    }

    /// <summary>Holds another party's public key; such an instance seals but cannot open.</summary>
    /// <param name="publicKeyHex">An X-Wing public key, or the X25519 public key of an adapter built against Reeve SDK 1.8 or earlier, as hex.</param>
    /// <exception cref="ArgumentException">The key is not hex of an X-Wing or an X25519 public key.</exception>
    public AdapterSecretEncryptor(string publicKeyHex)
    {
        PublicKeyFromHex(publicKeyHex, nameof(publicKeyHex));
        PublicKeyHex = publicKeyHex;
    }

    /// <summary>Seals <paramref name="plaintext"/> to the holder of the private key behind <paramref name="recipientPublicKeyHex"/>.</summary>
    /// <param name="plaintext">The secret.</param>
    /// <param name="recipientPublicKeyHex">The recipient's X-Wing public key, or the X25519 public key of an adapter built against Reeve SDK 1.8 or earlier, as hex.</param>
    /// <returns>The sealed secret as lowercase hex.</returns>
    /// <exception cref="ArgumentException">The key is not hex of an X-Wing or an X25519 public key.</exception>
    /// <exception cref="CryptographicException">The key has the size of a public key but is not a valid one.</exception>
    public string Encrypt(string plaintext, string recipientPublicKeyHex)
    {
        var recipientPublicKey = PublicKeyFromHex(recipientPublicKeyHex, nameof(recipientPublicKeyHex));
        var plaintextBytes = Encoding.UTF8.GetBytes(plaintext);
        try
        {
            return recipientPublicKey.Length == XWing.PublicKeySize
                ? ToHex(SealToXWing(plaintextBytes, recipientPublicKey))
                : ToHex(SealToLegacyX25519(plaintextBytes, recipientPublicKey));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintextBytes);
        }
    }

    /// <summary>Opens a secret sealed to this instance's <see cref="PublicKeyHex"/>.</summary>
    /// <param name="ciphertextWithMetadataHex">The sealed secret as hex.</param>
    /// <returns>The secret.</returns>
    /// <exception cref="InvalidOperationException">The instance holds only a public key.</exception>
    /// <exception cref="ArgumentException">The value is not hex, or too short to be a secret sealed with X-Wing.</exception>
    /// <exception cref="CryptographicException">The secret was not sealed to this key, or it was altered.</exception>
    public string Decrypt(string ciphertextWithMetadataHex)
    {
        if (_privateKey is null)
            throw new InvalidOperationException("This instance holds only a public key and cannot open a sealed secret.");

        var data = FromHex(ciphertextWithMetadataHex, nameof(ciphertextWithMetadataHex));
        if (data.Length < MinimumSealedLength)
            throw new ArgumentException(
                $"The sealed secret is {data.Length} bytes; a secret sealed with X-Wing is at least {MinimumSealedLength} bytes. " +
                "It was not sealed to this adapter's key: the sender has to seal to the key this adapter publishes.",
                nameof(ciphertextWithMetadataHex));

        var kemCiphertext = data.AsSpan(0, XWing.CiphertextSize);
        var nonce = data.AsSpan(XWing.CiphertextSize, ChaCha20Poly1305.NonceSize);
        var ciphertext = data.AsSpan(XWing.CiphertextSize + ChaCha20Poly1305.NonceSize);

        var sharedKey = new byte[XWing.SharedSecretSize];
        var plaintextBytes = new byte[ciphertext.Length - ChaCha20Poly1305.TagSize];
        try
        {
            XWing.Decapsulate(sharedKey, kemCiphertext, _privateKey);
            ChaCha20Poly1305.Decrypt(plaintextBytes, ciphertext, nonce, sharedKey);
            return Encoding.UTF8.GetString(plaintextBytes);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(sharedKey);
            CryptographicOperations.ZeroMemory(plaintextBytes);
        }
    }

    private static byte[] SealToXWing(ReadOnlySpan<byte> plaintext, ReadOnlySpan<byte> recipientPublicKey)
    {
        var result = new byte[XWing.CiphertextSize + ChaCha20Poly1305.NonceSize + plaintext.Length + ChaCha20Poly1305.TagSize];
        var kemCiphertext = result.AsSpan(0, XWing.CiphertextSize);
        var nonce = result.AsSpan(XWing.CiphertextSize, ChaCha20Poly1305.NonceSize);
        var ciphertext = result.AsSpan(XWing.CiphertextSize + ChaCha20Poly1305.NonceSize);

        var sharedKey = new byte[XWing.SharedSecretSize];
        try
        {
            XWing.Encapsulate(sharedKey, kemCiphertext, recipientPublicKey);
            SecureRandom.Fill(nonce);
            ChaCha20Poly1305.Encrypt(ciphertext, plaintext, nonce, sharedKey);
            return result;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(sharedKey);
        }
    }

#pragma warning disable ECCSEC0001
    private static byte[] SealToLegacyX25519(ReadOnlySpan<byte> plaintext, ReadOnlySpan<byte> recipientPublicKey)
    {
        var result = new byte[LegacyX25519PublicKeySize + ChaCha20Poly1305.NonceSize + plaintext.Length + ChaCha20Poly1305.TagSize];
        var ephemeralPublicKey = result.AsSpan(0, LegacyX25519PublicKeySize);
        var nonce = result.AsSpan(LegacyX25519PublicKeySize, ChaCha20Poly1305.NonceSize);
        var ciphertext = result.AsSpan(LegacyX25519PublicKeySize + ChaCha20Poly1305.NonceSize);

        var ephemeralPrivateKey = new byte[LegacyX25519PrivateKeySize];
        var sharedKey = new byte[LegacyX25519SharedKeySize];
        try
        {
            X25519.GenerateKeyPair(ephemeralPublicKey, ephemeralPrivateKey);
            X25519.DeriveSenderSharedKey(sharedKey, ephemeralPrivateKey, recipientPublicKey);
            SecureRandom.Fill(nonce);
            ChaCha20Poly1305.Encrypt(ciphertext, plaintext, nonce, sharedKey);
            return result;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(ephemeralPrivateKey);
            CryptographicOperations.ZeroMemory(sharedKey);
        }
    }
#pragma warning restore ECCSEC0001

    private static byte[] PublicKeyFromHex(string hex, string parameterName)
    {
        var key = FromHex(hex, parameterName);
        if (key.Length != XWing.PublicKeySize && key.Length != LegacyX25519PublicKeySize)
            throw new ArgumentException(
                $"The public key is {key.Length} bytes. An adapter's key is an X-Wing public key of {XWing.PublicKeySize} bytes, " +
                $"or the X25519 public key of {LegacyX25519PublicKeySize} bytes that an adapter built against Reeve SDK 1.8 or earlier publishes.",
                parameterName);
        return key;
    }

    private static string ToHex(ReadOnlySpan<byte> data)
    {
        var hex = new char[Encodings.GetToHexBufferSize(data)];
        Encodings.ToHex(hex, data);
        return new string(hex);
    }

    private static byte[] FromHex(string hex, string parameterName)
    {
        ArgumentNullException.ThrowIfNull(hex, parameterName);
        if (hex.Length % 2 != 0 || !hex.All(char.IsAsciiHexDigit))
            throw new ArgumentException("The value is not hex: it needs an even number of the characters 0-9, a-f and A-F.", parameterName);

        if (hex.Length == 0)
            return [];

        var data = new byte[Encodings.GetFromHexBufferSize(hex)];
        Encodings.FromHex(data, hex);
        return data;
    }
}
