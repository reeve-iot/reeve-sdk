using System.Security.Cryptography;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using Xunit;

namespace Reeve.PluginPackaging.Tests;

public sealed class PluginSignatureNativeTests : IDisposable
{
    private const string Digest = "0f1e2d3c4b5a69788796a5b4c3d2e1f00f1e2d3c4b5a69788796a5b4c3d2e1f0";
    private readonly MLDsa key = MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa65);

    public void Dispose() => key.Dispose();

    private static JsonObject Manifest() => JsonNode.Parse($$"""
        {"pluginTypeId":"acme","version":"1.0.0","executable":"acme","builds":[
          {"runtimeIdentifier":"linux-x64","sha256":"{{new string('a', 64)}}","minSdkVersion":"1.14.0"},
          {"runtimeIdentifier":"linux-arm64","sha256":"{{new string('b', 64)}}","minSdkVersion":"1.14.0"}]}
        """)!.AsObject();

    private string Sign(JsonObject manifest, string runtimeIdentifier)
    {
        var digest = PluginManifestDigest.Compute(manifest.ToJsonString(), runtimeIdentifier);
        manifest["builds"]!.AsArray().Single(build => build!["runtimeIdentifier"]!.GetValue<string>() == runtimeIdentifier)!["manifestSha256"] = digest;
        return Convert.ToBase64String(key.SignData(PluginBuildDigest.Payload(Digest, digest)));
    }

    private PluginSignatureStatus Verify(JsonObject manifest, string runtimeIdentifier, string signature) =>
        PluginSignatureVerifier.VerifyBuild(
            Convert.ToBase64String(key.ExportMLDsaPublicKey()), Digest, manifest.ToJsonString(), runtimeIdentifier, signature).Status;

    [Fact]
    public void A_signature_covers_the_build_of_its_platform_and_no_other()
    {
        var manifest = Manifest();
        var signature = Sign(manifest, "linux-x64");

        Verify(manifest, "linux-x64", signature).Should().Be(PluginSignatureStatus.Valid);
        Verify(manifest, "linux-arm64", signature).Should().Be(PluginSignatureStatus.Mismatch);

        manifest["builds"]!.AsArray().RemoveAt(1);
        Verify(manifest, "linux-x64", signature).Should().Be(PluginSignatureStatus.Valid);
    }

    [Fact]
    public void A_change_of_the_manifest_after_signing_is_reported_as_such()
    {
        var manifest = Manifest();
        var signature = Sign(manifest, "linux-x64");
        manifest["executable"] = "other";

        Verify(manifest, "linux-x64", signature).Should().Be(PluginSignatureStatus.ManifestMismatch);
    }

    [Fact]
    public void A_platform_the_manifest_has_no_build_for_cannot_be_verified()
    {
        var manifest = Manifest();
        var signature = Sign(manifest, "linux-x64");
        manifest["builds"]!.AsArray().RemoveAt(0);

        Verify(manifest, "linux-x64", signature).Should().Be(PluginSignatureStatus.InvalidManifest);
    }
}
