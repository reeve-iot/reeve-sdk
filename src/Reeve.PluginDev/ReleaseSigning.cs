using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Reeve.PluginPackaging;

namespace Reeve.PluginDev;

internal static class ReleaseSigning
{
    public static string? ResolveSignedBy(string? raw)
    {
        if (raw is null) return null;
        var label = raw.Trim();
        if (label.Length == 0 || label == "true") throw new PackException("--signed-by requires a label.");
        if (label.Length > 200 || label.Any(char.IsControl)) throw new PackException("--signed-by must be at most 200 characters without control characters.");
        return label;
    }

    public static bool HasSignerLabel(JsonObject manifest) =>
        manifest["signedBy"] is JsonValue label && label.TryGetValue<string>(out var committed) && !string.IsNullOrWhiteSpace(committed);

    public static void SignBuilds(JsonObject manifest, IReadOnlyDictionary<string, string> digests, MLDsa signingKey)
    {
        var coveredText = manifest.ToJsonString();
        foreach (var build in manifest[PluginManifestDigest.BuildsMember]!.AsArray().Select(entry => entry!.AsObject()))
        {
            var target = (build["targetFramework"] ?? build["runtimeIdentifier"])!.GetValue<string>();
            var manifestDigest = PluginManifestDigest.Compute(coveredText, target);
            build[PluginManifestDigest.DeclaredDigestMember] = manifestDigest;
            build[PluginManifestDigest.SignatureMember] = Convert.ToBase64String(
                signingKey.SignData(PluginBuildDigest.Payload(digests[target], manifestDigest)));
        }
    }

    private const string KeyAdvice = "Generate a signing key with: openssl genpkey -algorithm ML-DSA-65 -out key.pem (OpenSSL 3.5 or newer).";

    public static MLDsa ImportPrivateKey(string pem)
    {
        if (!MLDsa.IsSupported)
            throw new PackException("This platform's crypto provider has no ML-DSA-65, so a release cannot be signed here. Sign in CI on Linux with OpenSSL 3.5 or newer, for example on ubuntu-26.04, as the plugin template's release workflow does.");
        if (PemEncoding.TryFind(pem, out var encrypted) && pem.AsSpan(encrypted.Label).SequenceEqual("ENCRYPTED PRIVATE KEY"))
            throw new PackException("The --key file is an encrypted private key, and encrypted keys are not accepted. Write an unencrypted copy with: openssl pkey -in encrypted.pem -out key.pem");
        if (!PemEncoding.TryFind(pem, out var fields) || !pem.AsSpan(fields.Label).SequenceEqual("PRIVATE KEY"))
            throw new PackException($"The --key file is not a PKCS#8 PEM private key. {KeyAdvice}");
        MLDsa key;
        try { key = MLDsa.ImportFromPem(pem); }
        catch (Exception ex) when (ex is CryptographicException or ArgumentException)
        {
            throw new PackException($"The --key file is not an ML-DSA-65 private key in PKCS#8 PEM. {KeyAdvice}");
        }
        if (key.Algorithm != MLDsaAlgorithm.MLDsa65)
        {
            key.Dispose();
            throw new PackException($"The --key file is an ML-DSA key of another parameter set; releases are signed with ML-DSA-65. {KeyAdvice}");
        }
        return key;
    }
}
