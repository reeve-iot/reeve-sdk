namespace Reeve.PluginPackaging;

/// <summary>The outcome class of a signature verification.</summary>
public enum PluginSignatureStatus
{
    /// <summary>The signature verifies under the public key.</summary>
    Valid,

    /// <summary>The signature is well formed and does not verify: the payload or the key differs from the signer's.</summary>
    Mismatch,

    /// <summary>The public key is not the base64 of 1952 bytes, or is not an ML-DSA-65 public key.</summary>
    InvalidPublicKey,

    /// <summary>The signature is not base64 or does not decode to the 3309 bytes of an ML-DSA-65 signature.</summary>
    InvalidSignature,

    /// <summary>The platform has no ML-DSA, so nothing can be verified.</summary>
    Unsupported
}

/// <summary>The result of verifying a build signature.</summary>
public sealed class PluginSignatureResult(PluginSignatureStatus status, string message)
{
    /// <summary>The outcome class.</summary>
    public PluginSignatureStatus Status { get; } = status;

    /// <summary>A sentence that says what is wrong, or that the signature is valid.</summary>
    public string Message { get; } = message;

    /// <summary>Whether the signature verifies.</summary>
    public bool IsValid => Status == PluginSignatureStatus.Valid;
}

/// <summary>Verifies the ML-DSA-65 signature of a plugin build.</summary>
public static class PluginSignatureVerifier
{
    /// <summary>The length of a raw ML-DSA-65 public key.</summary>
    public const int PublicKeyLength = 1952;

    /// <summary>The length of an ML-DSA-65 signature.</summary>
    public const int SignatureLength = 3309;

    /// <summary>The length of the base64 text of a signature.</summary>
    public const int SignatureBase64Length = 4412;

    /// <summary>Whether this platform can verify and make ML-DSA signatures.</summary>
    public static bool IsSupported => throw new NotImplementedException();

    /// <summary>Verifies a signature over the payload of a native build.</summary>
    /// <param name="publicKeyBase64">The base64 of the 1952 raw bytes of the ML-DSA-65 public key.</param>
    /// <param name="buildDigest">The digest <see cref="PluginBuildDigest.Compute"/> returns.</param>
    /// <param name="signatureBase64">The base64 signature of the manifest's build.</param>
    public static PluginSignatureResult VerifyBuild(string publicKeyBase64, string buildDigest, string signatureBase64) =>
        throw new NotImplementedException();

    /// <summary>Verifies a signature over a single-file artefact.</summary>
    /// <param name="publicKeyBase64">The base64 of the 1952 raw bytes of the ML-DSA-65 public key.</param>
    /// <param name="sha256Hex">The lowercase hex SHA-256 of the file.</param>
    /// <param name="signatureBase64">The base64 signature of the manifest.</param>
    public static PluginSignatureResult VerifySingleFile(string publicKeyBase64, string sha256Hex, string signatureBase64) =>
        throw new NotImplementedException();

    /// <summary>Verifies a signature over a payload.</summary>
    /// <param name="publicKeyBase64">The base64 of the 1952 raw bytes of the ML-DSA-65 public key.</param>
    /// <param name="payload">The signed bytes.</param>
    /// <param name="signatureBase64">The base64 signature.</param>
    public static PluginSignatureResult Verify(string publicKeyBase64, ReadOnlySpan<byte> payload, string signatureBase64) =>
        throw new NotImplementedException();
}
