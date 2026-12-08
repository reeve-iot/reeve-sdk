using System.Security.Cryptography;
using System.Text.Json;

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

    /// <summary>The digest or hash is not 64 lowercase hexadecimal characters.</summary>
    InvalidPayload,

    /// <summary>The platform has no ML-DSA, so nothing can be verified.</summary>
    Unsupported,

    /// <summary>The manifest differs from the one the signer signed: it hashes to another <see cref="PluginManifestDigest"/> than the digest its signer declared.</summary>
    ManifestMismatch,

    /// <summary>The manifest cannot be verified: it is not valid JSON, holds a duplicate member name or a number that is not an integer within ±2^53, or has no build with that target framework.</summary>
    InvalidManifest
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
    public static bool IsSupported => MLDsa.IsSupported;

    /// <summary>Verifies a signature over the payload of a native build and the manifest that declares it.</summary>
    /// <param name="publicKeyBase64">The base64 of the 1952 raw bytes of the ML-DSA-65 public key.</param>
    /// <param name="buildDigest">The digest <see cref="PluginBuildDigest.Compute"/> returns.</param>
    /// <param name="manifestJson">The decoded text of <c>reeve-plugin.json</c>, without a byte order mark.</param>
    /// <param name="targetFramework">The <c>targetFramework</c> of the build in <c>builds</c> the signature belongs to.</param>
    /// <param name="signatureBase64">The base64 signature of the manifest's build.</param>
    public static PluginSignatureResult VerifyBuild(string publicKeyBase64, string buildDigest, string manifestJson, string targetFramework, string signatureBase64) =>
        IsLowercaseSha256Hex(buildDigest)
            ? VerifyWithManifest(publicKeyBase64, buildDigest, manifestJson, targetFramework ?? "", signatureBase64)
            : InvalidPayload("digest");

    /// <summary>Verifies a signature over a single-file artefact and the manifest that declares it.</summary>
    /// <param name="publicKeyBase64">The base64 of the 1952 raw bytes of the ML-DSA-65 public key.</param>
    /// <param name="sha256Hex">The lowercase hex SHA-256 of the file.</param>
    /// <param name="manifestJson">The decoded text of <c>reeve-plugin.json</c>, without a byte order mark.</param>
    /// <param name="signatureBase64">The base64 signature of the manifest.</param>
    public static PluginSignatureResult VerifySingleFile(string publicKeyBase64, string sha256Hex, string manifestJson, string signatureBase64) =>
        IsLowercaseSha256Hex(sha256Hex)
            ? VerifyWithManifest(publicKeyBase64, sha256Hex, manifestJson, null, signatureBase64)
            : InvalidPayload("hash");

    /// <summary>Verifies a signature over a payload, in pure ML-DSA-65 mode with an empty context.</summary>
    /// <param name="publicKeyBase64">The base64 of the 1952 raw bytes of the ML-DSA-65 public key.</param>
    /// <param name="payload">The signed bytes.</param>
    /// <param name="signatureBase64">The base64 signature.</param>
    public static PluginSignatureResult Verify(string publicKeyBase64, ReadOnlySpan<byte> payload, string signatureBase64)
    {
        if (!MLDsa.IsSupported)
            return new PluginSignatureResult(PluginSignatureStatus.Unsupported,
                "This platform's crypto provider has no ML-DSA-65, so a signature cannot be verified.");

        if (!TryDecode(publicKeyBase64, PublicKeyLength, out var publicKey, out var publicKeyProblem))
            return new PluginSignatureResult(PluginSignatureStatus.InvalidPublicKey,
                $"The public key must be the base64 of the {PublicKeyLength} bytes of an ML-DSA-65 public key: {publicKeyProblem}.");

        if (!TryDecode(signatureBase64, SignatureLength, out var signature, out var signatureProblem))
            return new PluginSignatureResult(PluginSignatureStatus.InvalidSignature,
                $"The signature must be the base64 of the {SignatureLength} bytes of an ML-DSA-65 signature: {signatureProblem}.");

        MLDsa verifier;
        try { verifier = MLDsa.ImportMLDsaPublicKey(MLDsaAlgorithm.MLDsa65, publicKey); }
        catch (CryptographicException)
        {
            return new PluginSignatureResult(PluginSignatureStatus.InvalidPublicKey, "The public key is not an ML-DSA-65 public key.");
        }

        using (verifier)
            return verifier.VerifyData(payload, signature)
                ? new PluginSignatureResult(PluginSignatureStatus.Valid, "The signature is valid.")
                : new PluginSignatureResult(PluginSignatureStatus.Mismatch, "The signature does not verify under this public key for this payload.");
    }

    private static PluginSignatureResult VerifyWithManifest(
        string publicKeyBase64, string artefactDigest, string manifestJson, string? targetFramework, string signatureBase64)
    {
        if (manifestJson is null)
            return new PluginSignatureResult(PluginSignatureStatus.InvalidManifest, "The manifest text is missing.");

        string manifestDigest;
        try { manifestDigest = PluginManifestDigest.Compute(manifestJson, targetFramework); }
        catch (PluginManifestDigestException ex)
        {
            return new PluginSignatureResult(PluginSignatureStatus.InvalidManifest, ex.Message);
        }

        var payload = targetFramework is null
            ? PluginBuildDigest.SingleFilePayload(artefactDigest, manifestDigest)
            : PluginBuildDigest.Payload(artefactDigest, manifestDigest);
        var result = Verify(publicKeyBase64, payload, signatureBase64);
        if (result.Status != PluginSignatureStatus.Mismatch)
            return result;

        var declared = DeclaredManifestDigest(manifestJson, targetFramework);
        return declared is not null && !string.Equals(declared, manifestDigest, StringComparison.Ordinal)
            ? new PluginSignatureResult(PluginSignatureStatus.ManifestMismatch,
                "The manifest was changed after it was signed: its digest differs from the one the signer declared.")
            : result;
    }

    private static string? DeclaredManifestDigest(string manifestJson, string? targetFramework)
    {
        using var document = JsonDocument.Parse(manifestJson);
        var holder = document.RootElement;
        if (targetFramework is not null)
        {
            if (!holder.TryGetProperty(PluginManifestDigest.BuildsMember, out var builds))
                return null;
            var match = builds.EnumerateArray().FirstOrDefault(build =>
                build.ValueKind == JsonValueKind.Object
                && build.TryGetProperty("targetFramework", out var framework)
                && framework.ValueKind == JsonValueKind.String
                && string.Equals(framework.GetString(), targetFramework, StringComparison.Ordinal));
            if (match.ValueKind != JsonValueKind.Object)
                return null;
            holder = match;
        }

        return holder.TryGetProperty(PluginManifestDigest.DeclaredDigestMember, out var declared) && declared.ValueKind == JsonValueKind.String
            ? declared.GetString()
            : null;
    }

    private static PluginSignatureResult InvalidPayload(string name) =>
        new(PluginSignatureStatus.InvalidPayload, $"The {name} must be 64 lowercase hexadecimal characters.");

    private static bool IsLowercaseSha256Hex(string? value) =>
        value is { Length: 64 } && value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static bool TryDecode(string text, int expectedLength, out byte[] bytes, out string problem)
    {
        bytes = [];
        problem = "";
        if (string.IsNullOrEmpty(text) || text.Any(char.IsWhiteSpace))
        {
            problem = "it is empty or contains whitespace";
            return false;
        }

        var maximumLength = (expectedLength + 2) / 3 * 4;
        if (text.Length > maximumLength)
        {
            problem = $"it is {text.Length} characters long and at most {maximumLength} are possible";
            return false;
        }

        var buffer = new byte[text.Length / 4 * 3 + 3];
        if (!Convert.TryFromBase64String(text, buffer, out var written))
        {
            problem = "it is not valid base64";
            return false;
        }

        if (written != expectedLength)
        {
            problem = $"it decodes to {written} bytes";
            return false;
        }

        bytes = buffer[..written];
        return true;
    }
}
