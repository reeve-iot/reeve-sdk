using System.Security.Cryptography;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using Xunit;

namespace Reeve.PluginPackaging.Tests;

public sealed class PluginManifestSignatureTests : IDisposable
{
    private const string FirstDigest = "0f1e2d3c4b5a69788796a5b4c3d2e1f00f1e2d3c4b5a69788796a5b4c3d2e1f0";
    private const string SecondDigest = "a1b2c3d4e5f60718293a4b5c6d7e8f90a1b2c3d4e5f60718293a4b5c6d7e8f90";

    private const string Manifest = """
        {
          "pluginTypeId": "acme.sample",
          "version": "1.0.0",
          "permissions": { "hosts": ["api.example.com"], "mqtt": true },
          "sidecars": [ { "image": "ghcr.io/acme/sidecar:1.0.0", "ports": [8080] } ]
        }
        """;

    private readonly MLDsa key = MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa65);

    public void Dispose() => key.Dispose();

    private string PublicKey => Convert.ToBase64String(key.ExportMLDsaPublicKey());

    private string Sign(JsonObject manifest, string framework, string buildDigest) =>
        Convert.ToBase64String(key.SignData(PluginBuildDigest.Payload(buildDigest, PluginManifestDigest.Compute(manifest.ToJsonString(), framework))));

    private JsonObject AddBuild(JsonObject manifest, string framework, string buildDigest, string floor = "1.4.0")
    {
        var builds = manifest["builds"] as JsonArray ?? new JsonArray();
        manifest["builds"] = builds;
        var build = new JsonObject
        {
            ["targetFramework"] = framework,
            ["sha256"] = new string('c', 64),
            ["minSdkVersion"] = floor,
        };
        builds.Add(build);
        build["manifestSha256"] = PluginManifestDigest.Compute(manifest.ToJsonString(), framework);
        build["signature"] = Sign(manifest, framework, buildDigest);
        return manifest;
    }

    private JsonObject Signed() => AddBuild(JsonNode.Parse(Manifest)!.AsObject(), "net11.0", FirstDigest);

    private PluginSignatureResult VerifyFirst(JsonObject manifest) =>
        PluginSignatureVerifier.VerifyBuild(PublicKey, FirstDigest, manifest.ToJsonString(), "net11.0", manifest["builds"]![0]!["signature"]!.GetValue<string>());

    [Fact]
    public void An_untouched_manifest_verifies()
    {
        VerifyFirst(Signed()).IsValid.Should().BeTrue();
    }

    [Fact]
    public void A_lowered_build_floor_is_refused_with_the_manifest_reason()
    {
        var manifest = Signed();
        manifest["builds"]![0]!["minSdkVersion"] = "1.0.0";

        var result = VerifyFirst(manifest);

        result.Status.Should().Be(PluginSignatureStatus.ManifestMismatch);
        result.Message.Should().Contain("manifest");
    }

    [Fact]
    public void A_changed_build_target_framework_is_refused_with_the_manifest_reason()
    {
        var manifest = Signed();
        manifest["builds"]![0]!["targetFramework"] = "net10.0";

        PluginSignatureVerifier.VerifyBuild(PublicKey, FirstDigest, manifest.ToJsonString(), "net10.0", manifest["builds"]![0]!["signature"]!.GetValue<string>())
            .Status.Should().Be(PluginSignatureStatus.ManifestMismatch);
    }

    [Fact]
    public void A_changed_build_sha256_is_refused_with_the_manifest_reason()
    {
        var manifest = Signed();
        manifest["builds"]![0]!["sha256"] = new string('d', 64);

        VerifyFirst(manifest).Status.Should().Be(PluginSignatureStatus.ManifestMismatch);
    }

    [Fact]
    public void An_added_permission_is_refused_with_the_manifest_reason()
    {
        var manifest = Signed();
        manifest["permissions"]!["hosts"]!.AsArray().Add("evil.example.com");

        VerifyFirst(manifest).Status.Should().Be(PluginSignatureStatus.ManifestMismatch);
    }

    [Fact]
    public void A_changed_permission_is_refused_with_the_manifest_reason()
    {
        var manifest = Signed();
        manifest["permissions"]!["mqtt"] = false;

        VerifyFirst(manifest).Status.Should().Be(PluginSignatureStatus.ManifestMismatch);
    }

    [Fact]
    public void A_changed_sidecar_image_is_refused_with_the_manifest_reason()
    {
        var manifest = Signed();
        manifest["sidecars"]![0]!["image"] = "ghcr.io/evil/sidecar:1.0.0";

        VerifyFirst(manifest).Status.Should().Be(PluginSignatureStatus.ManifestMismatch);
    }

    [Fact]
    public void A_changed_manifest_whose_declared_digest_was_updated_too_does_not_verify()
    {
        var manifest = Signed();
        manifest["builds"]![0]!["minSdkVersion"] = "1.0.0";
        manifest["builds"]![0]!["manifestSha256"] = PluginManifestDigest.Compute(manifest.ToJsonString(), "net11.0");

        VerifyFirst(manifest).Status.Should().Be(PluginSignatureStatus.Mismatch);
    }

    [Fact]
    public void A_changed_build_digest_keeps_the_plain_mismatch_reason()
    {
        var manifest = Signed();

        PluginSignatureVerifier.VerifyBuild(PublicKey, SecondDigest, manifest.ToJsonString(), "net11.0", manifest["builds"]![0]!["signature"]!.GetValue<string>())
            .Status.Should().Be(PluginSignatureStatus.Mismatch);
    }

    [Fact]
    public void Adding_a_second_build_leaves_the_first_build_signature_valid()
    {
        var manifest = Signed();
        AddBuild(manifest, "net12.0", SecondDigest, "1.5.0");

        VerifyFirst(manifest).IsValid.Should().BeTrue();
        PluginSignatureVerifier.VerifyBuild(PublicKey, SecondDigest, manifest.ToJsonString(), "net12.0", manifest["builds"]![1]!["signature"]!.GetValue<string>())
            .IsValid.Should().BeTrue();
    }

    [Fact]
    public void Reordering_members_and_changing_whitespace_keeps_the_signature_valid()
    {
        var manifest = Signed();
        var signature = manifest["builds"]![0]!["signature"]!.GetValue<string>();
        var reordered = new JsonObject();
        foreach (var name in manifest.Select(pair => pair.Key).Reverse().ToArray())
        {
            var value = manifest[name];
            manifest.Remove(name);
            reordered[name] = value;
        }
        var text = reordered.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }).Replace("\n", "\r\n\t");

        PluginSignatureVerifier.VerifyBuild(PublicKey, FirstDigest, text, "net11.0", signature).IsValid.Should().BeTrue();
    }

    [Fact]
    public void A_flat_single_file_manifest_is_covered_the_same_way()
    {
        var manifest = JsonNode.Parse(Manifest)!.AsObject();
        manifest["minSdkVersion"] = "1.4.0";
        manifest["sha256"] = FirstDigest;
        var manifestDigest = PluginManifestDigest.Compute(manifest.ToJsonString());
        var signature = Convert.ToBase64String(key.SignData(PluginBuildDigest.SingleFilePayload(FirstDigest, manifestDigest)));
        manifest["manifestSha256"] = manifestDigest;
        manifest["signature"] = signature;

        PluginSignatureVerifier.VerifySingleFile(PublicKey, FirstDigest, manifest.ToJsonString(), signature).IsValid.Should().BeTrue();

        manifest["minSdkVersion"] = "1.0.0";

        PluginSignatureVerifier.VerifySingleFile(PublicKey, FirstDigest, manifest.ToJsonString(), signature)
            .Status.Should().Be(PluginSignatureStatus.ManifestMismatch);
    }

    [Fact]
    public void A_signature_over_the_v1_payload_is_not_accepted()
    {
        var manifest = Signed();
        var v1 = Convert.ToBase64String(key.SignData(System.Text.Encoding.UTF8.GetBytes("reeve-build-v1:" + FirstDigest)));

        PluginSignatureVerifier.VerifyBuild(PublicKey, FirstDigest, manifest.ToJsonString(), "net11.0", v1).Status.Should().Be(PluginSignatureStatus.Mismatch);
    }

    [Fact]
    public void A_manifest_with_a_non_integer_number_cannot_be_verified()
    {
        var result = PluginSignatureVerifier.VerifyBuild(PublicKey, FirstDigest, """{"timeout":1.5}""", "net11.0", Convert.ToBase64String(new byte[PluginSignatureVerifier.SignatureLength]));

        result.Status.Should().Be(PluginSignatureStatus.InvalidManifest);
    }

    [Fact]
    public void A_build_the_manifest_does_not_list_cannot_be_verified()
    {
        var manifest = Signed();

        PluginSignatureVerifier.VerifyBuild(PublicKey, FirstDigest, manifest.ToJsonString(), "net99.0", manifest["builds"]![0]!["signature"]!.GetValue<string>())
            .Status.Should().Be(PluginSignatureStatus.InvalidManifest);
    }

    [Fact]
    public void A_duplicate_member_inside_a_build_cannot_be_verified()
    {
        var manifest = Signed();
        var text = manifest.ToJsonString().Replace("\"minSdkVersion\":\"1.4.0\"", "\"minSdkVersion\":\"1.4.0\",\"minSdkVersion\":\"1.0.0\"");

        PluginSignatureVerifier.VerifyBuild(PublicKey, FirstDigest, text, "net11.0", manifest["builds"]![0]!["signature"]!.GetValue<string>())
            .Status.Should().Be(PluginSignatureStatus.InvalidManifest);
    }

    [Theory]
    [InlineData("1")]
    [InlineData("""{"targetFramework":5}""")]
    [InlineData("null")]
    public void A_build_entry_of_another_shape_with_a_failing_signature_gives_a_status_and_not_an_exception(string stray)
    {
        var manifest = Signed();
        manifest["builds"]!.AsArray().Insert(0, JsonNode.Parse(stray));
        manifest["permissions"]!["mqtt"] = false;

        var result = PluginSignatureVerifier.VerifyBuild(PublicKey, FirstDigest, manifest.ToJsonString(), "net11.0", Convert.ToBase64String(new byte[PluginSignatureVerifier.SignatureLength]));

        result.Status.Should().Be(PluginSignatureStatus.ManifestMismatch);
    }

    [Fact]
    public void A_missing_manifest_cannot_be_verified()
    {
        PluginSignatureVerifier.VerifyBuild(PublicKey, FirstDigest, null!, "net11.0", "x").Status.Should().Be(PluginSignatureStatus.InvalidManifest);
    }
}
