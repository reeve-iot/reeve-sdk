namespace Reeve.Tests.Shared;

internal static class MlDsaVector
{
    private static string Read(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "MlDsaVector", name));

    public static string PrivateKeyPem => Read("key.pem");
    public static string PublicKeyBase64 => Read("public.b64");
    public static string Digest => Read("digest.txt");
    public static string ManifestJson => Read("manifest.json");
    public static string ManifestDigest => Read("manifest-digest.txt");
    public static string SingleManifestJson => Read("single-manifest.json");
    public static string SingleManifestDigest => Read("single-manifest-digest.txt");
    public static string SingleSignatureBase64 => Read("single-signature.b64");
    public static string SignatureBase64 => Read("signature.b64");
}
