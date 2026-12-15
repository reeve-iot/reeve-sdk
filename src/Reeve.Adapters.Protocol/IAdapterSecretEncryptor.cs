namespace Reeve.Adapters.Protocol;

/// <summary>Seals a secret to an adapter's public key and opens it inside that adapter.</summary>
public interface IAdapterSecretEncryptor
{
    /// <summary>The public key, as hex, that a sender seals to.</summary>
    string PublicKeyHex { get; }

    /// <summary>Seals <paramref name="plaintext"/> to the holder of the private key behind <paramref name="recipientPublicKeyHex"/>.</summary>
    /// <param name="plaintext">The secret.</param>
    /// <param name="recipientPublicKeyHex">The recipient's public key as hex.</param>
    /// <returns>The sealed secret as hex.</returns>
    string Encrypt(string plaintext, string recipientPublicKeyHex);

    /// <summary>Opens a secret sealed to <see cref="PublicKeyHex"/>.</summary>
    /// <param name="ciphertextWithMetadataHex">The sealed secret as hex.</param>
    /// <returns>The secret.</returns>
    string Decrypt(string ciphertextWithMetadataHex);
}
