using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using Reeve.Tests.Shared;
using Xunit;

namespace Reeve.PluginPackaging.Tests;

public sealed class PluginSignatureVerifierTests : IDisposable
{
    private const string Digest = "0f1e2d3c4b5a69788796a5b4c3d2e1f00f1e2d3c4b5a69788796a5b4c3d2e1f0";
    private const string Json = """{"pluginTypeId":"acme.sample","version":"1.0.0","permissions":["mqtt"],"builds":[{"targetFramework":"net11.0","sha256":"cccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccc","minSdkVersion":"1.4.0"}]}""";
    private const string FlatJson = """{"pluginTypeId":"acme.sample","version":"1.0.0","sha256":"cccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccc","minSdkVersion":"1.4.0"}""";
    private static readonly string ManifestDigest = PluginManifestDigest.Compute(Json, "net11.0");
    private static readonly string FlatDigest = PluginManifestDigest.Compute(FlatJson);
    private readonly MLDsa key = MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa65);

    public void Dispose() => key.Dispose();

    private string PublicKey => Convert.ToBase64String(key.ExportMLDsaPublicKey());

    private string SignBuild(string digest) => Convert.ToBase64String(key.SignData(PluginBuildDigest.Payload(digest, ManifestDigest)));

    [Fact]
    public void ML_DSA_is_available_on_the_platform_that_runs_the_signature_tests()
    {
        MLDsa.IsSupported.Should().BeTrue("the signature tests need OpenSSL 3.5 or newer; run them on a runner that has it");
        PluginSignatureVerifier.IsSupported.Should().BeTrue();
    }

    [Fact]
    public void A_signature_over_the_build_payload_verifies_with_the_matching_public_key()
    {
        var result = PluginSignatureVerifier.VerifyBuild(PublicKey, Digest, Json, "net11.0", SignBuild(Digest));

        result.IsValid.Should().BeTrue(result.Message);
        result.Status.Should().Be(PluginSignatureStatus.Valid);
    }

    [Fact]
    public void A_tampered_digest_does_not_verify()
    {
        var signature = SignBuild(Digest);

        var result = PluginSignatureVerifier.VerifyBuild(PublicKey, Digest[..^1] + "1", Json, "net11.0", signature);

        result.Status.Should().Be(PluginSignatureStatus.Mismatch);
        result.IsValid.Should().BeFalse();
    }

    [Fact]
    public void A_signature_over_a_bare_digest_without_the_build_prefix_does_not_verify_as_a_build()
    {
        var bare = Convert.ToBase64String(key.SignData(Encoding.UTF8.GetBytes(Digest)));

        PluginSignatureVerifier.VerifyBuild(PublicKey, Digest, Json, "net11.0", bare).Status.Should().Be(PluginSignatureStatus.Mismatch);
    }

    [Fact]
    public void A_tampered_signature_does_not_verify()
    {
        var bytes = key.SignData(PluginBuildDigest.Payload(Digest, ManifestDigest));
        bytes[100] ^= 0x01;

        PluginSignatureVerifier.VerifyBuild(PublicKey, Digest, Json, "net11.0", Convert.ToBase64String(bytes)).Status.Should().Be(PluginSignatureStatus.Mismatch);
    }

    [Fact]
    public void Another_key_does_not_verify_the_signature()
    {
        using var other = MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa65);

        var result = PluginSignatureVerifier.VerifyBuild(Convert.ToBase64String(other.ExportMLDsaPublicKey()), Digest, Json, "net11.0", SignBuild(Digest));

        result.Status.Should().Be(PluginSignatureStatus.Mismatch);
    }

    [Fact]
    public void A_build_signature_does_not_verify_as_a_single_file_signature_of_the_same_hash()
    {
        PluginSignatureVerifier.VerifySingleFile(PublicKey, Digest, FlatJson, SignBuild(Digest)).Status.Should().Be(PluginSignatureStatus.Mismatch);
    }

    [Fact]
    public void A_signature_over_a_single_file_hash_verifies_and_is_not_a_build_signature()
    {
        var signature = Convert.ToBase64String(key.SignData(PluginBuildDigest.SingleFilePayload(Digest, FlatDigest)));

        PluginSignatureVerifier.VerifySingleFile(PublicKey, Digest, FlatJson, signature).IsValid.Should().BeTrue();
        PluginSignatureVerifier.VerifyBuild(PublicKey, Digest, Json, "net11.0", signature).Status.Should().Be(PluginSignatureStatus.Mismatch);
    }

    [Fact]
    public void A_signature_made_with_a_context_does_not_verify()
    {
        var signature = Convert.ToBase64String(key.SignData(PluginBuildDigest.Payload(Digest, ManifestDigest), "reeve"u8.ToArray()));

        PluginSignatureVerifier.VerifyBuild(PublicKey, Digest, Json, "net11.0", signature).Status.Should().Be(PluginSignatureStatus.Mismatch);
    }

    [Fact]
    public void An_Ed25519_shaped_signature_is_refused_by_length()
    {
        var result = PluginSignatureVerifier.VerifyBuild(PublicKey, Digest, Json, "net11.0", Convert.ToBase64String(new byte[64]));

        result.Status.Should().Be(PluginSignatureStatus.InvalidSignature);
        result.Message.Should().Contain("3309").And.Contain("64");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not base64 !!")]
    public void An_empty_or_malformed_signature_is_refused(string signature)
    {
        PluginSignatureVerifier.VerifyBuild(PublicKey, Digest, Json, "net11.0", signature).Status.Should().Be(PluginSignatureStatus.InvalidSignature);
    }

    [Fact]
    public void A_truncated_signature_is_refused()
    {
        var signature = SignBuild(Digest);

        PluginSignatureVerifier.VerifyBuild(PublicKey, Digest, Json, "net11.0", signature[..^8]).Status.Should().Be(PluginSignatureStatus.InvalidSignature);
    }

    [Fact]
    public void An_Ed25519_shaped_public_key_is_refused_by_length()
    {
        var result = PluginSignatureVerifier.VerifyBuild(Convert.ToBase64String(new byte[32]), Digest, Json, "net11.0", SignBuild(Digest));

        result.Status.Should().Be(PluginSignatureStatus.InvalidPublicKey);
        result.Message.Should().Contain("1952").And.Contain("32");
    }

    [Theory]
    [InlineData("")]
    [InlineData("%%%")]
    public void An_empty_or_malformed_public_key_is_refused(string publicKey)
    {
        PluginSignatureVerifier.VerifyBuild(publicKey, Digest, Json, "net11.0", SignBuild(Digest)).Status.Should().Be(PluginSignatureStatus.InvalidPublicKey);
    }

    [Fact]
    public void An_all_zero_public_key_does_not_verify()
    {
        var result = PluginSignatureVerifier.VerifyBuild(Convert.ToBase64String(new byte[PluginSignatureVerifier.PublicKeyLength]), Digest, Json, "net11.0", SignBuild(Digest));

        result.IsValid.Should().BeFalse();
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("0F1E2D3C4B5A69788796A5B4C3D2E1F00F1E2D3C4B5A69788796A5B4C3D2E1F0")]
    [InlineData("0f1e2d3c4b5a69788796a5b4c3d2e1f00f1e2d3c4b5a69788796a5b4c3d2e1f")]
    [InlineData("0f1e2d3c4b5a69788796a5b4c3d2e1f00f1e2d3c4b5a69788796a5b4c3d2e1f00")]
    [InlineData("reeve-build-v1:0f1e2d3c4b5a69788796a5b4c3d2e1f00f1e2d3c4b5a69788796a5b4c3d2e1f0")]
    [InlineData("zf1e2d3c4b5a69788796a5b4c3d2e1f00f1e2d3c4b5a69788796a5b4c3d2e1f0")]
    public void A_digest_or_hash_that_is_not_64_lowercase_hex_is_refused_by_both_methods(string value)
    {
        var signature = SignBuild(Digest);

        PluginSignatureVerifier.VerifyBuild(PublicKey, value, Json, "net11.0", signature).Status.Should().Be(PluginSignatureStatus.InvalidPayload);
        PluginSignatureVerifier.VerifySingleFile(PublicKey, value, FlatJson, signature).Status.Should().Be(PluginSignatureStatus.InvalidPayload);
    }

    [Fact]
    public void A_null_argument_is_a_refusal_and_not_an_exception()
    {
        var signature = SignBuild(Digest);

        PluginSignatureVerifier.VerifyBuild(PublicKey, null!, Json, "net11.0", signature).Status.Should().Be(PluginSignatureStatus.InvalidPayload);
        PluginSignatureVerifier.VerifySingleFile(PublicKey, null!, FlatJson, signature).Status.Should().Be(PluginSignatureStatus.InvalidPayload);
        PluginSignatureVerifier.VerifyBuild(null!, Digest, Json, "net11.0", signature).Status.Should().Be(PluginSignatureStatus.InvalidPublicKey);
        PluginSignatureVerifier.VerifyBuild(PublicKey, Digest, Json, "net11.0", null!).Status.Should().Be(PluginSignatureStatus.InvalidSignature);
    }

    [Fact]
    public void A_signature_with_surrounding_whitespace_is_refused_as_the_manifest_rules_refuse_it()
    {
        var signature = SignBuild(Digest);

        PluginSignatureVerifier.VerifyBuild(PublicKey, Digest, Json, "net11.0", signature + "\n").Status.Should().Be(PluginSignatureStatus.InvalidSignature);
        PluginManifestSignatureRules.ValidateSignatureFields(signature + "\n", null).Should().NotBeEmpty();
    }

    [Fact]
    public void An_oversized_signature_or_key_is_refused_without_being_decoded()
    {
        var huge = new string('A', 20_000_000);

        PluginSignatureVerifier.VerifyBuild(PublicKey, Digest, Json, "net11.0", huge).Status.Should().Be(PluginSignatureStatus.InvalidSignature);
        PluginSignatureVerifier.VerifyBuild(huge, Digest, Json, "net11.0", SignBuild(Digest)).Status.Should().Be(PluginSignatureStatus.InvalidPublicKey);
    }

    [Fact]
    public void A_signature_OpenSSL_made_over_a_build_payload_verifies()
    {
        var result = PluginSignatureVerifier.VerifyBuild(MlDsaVector.PublicKeyBase64, MlDsaVector.Digest, MlDsaVector.ManifestJson, "net11.0", MlDsaVector.SignatureBase64);

        result.IsValid.Should().BeTrue(result.Message);
    }

    [Fact]
    public void The_OpenSSL_signature_does_not_verify_for_another_digest_or_as_a_single_file()
    {
        var other = MlDsaVector.Digest[..^1] + (MlDsaVector.Digest[^1] == '0' ? "1" : "0");

        PluginSignatureVerifier.VerifyBuild(MlDsaVector.PublicKeyBase64, other, MlDsaVector.ManifestJson, "net11.0", MlDsaVector.SignatureBase64).Status.Should().Be(PluginSignatureStatus.Mismatch);
        PluginSignatureVerifier.VerifySingleFile(MlDsaVector.PublicKeyBase64, MlDsaVector.Digest, MlDsaVector.ManifestJson, MlDsaVector.SignatureBase64).Status.Should().Be(PluginSignatureStatus.Mismatch);
    }

    [Fact]
    public void The_manifest_digest_of_the_OpenSSL_vector_equals_the_one_an_independent_canonicaliser_computed()
    {
        PluginManifestDigest.Compute(MlDsaVector.ManifestJson, "net11.0").Should().Be(MlDsaVector.ManifestDigest);
        PluginManifestDigest.Compute(MlDsaVector.SingleManifestJson).Should().Be(MlDsaVector.SingleManifestDigest);
    }

    [Fact]
    public void A_signature_OpenSSL_made_over_a_single_file_payload_verifies_and_is_not_a_build_signature()
    {
        var hex = MlDsaVector.Digest;

        PluginSignatureVerifier.VerifySingleFile(MlDsaVector.PublicKeyBase64, hex, MlDsaVector.SingleManifestJson, MlDsaVector.SingleSignatureBase64)
            .IsValid.Should().BeTrue();
        PluginSignatureVerifier.VerifySingleFile(MlDsaVector.PublicKeyBase64, hex, MlDsaVector.SingleManifestJson, MlDsaVector.SignatureBase64)
            .Status.Should().Be(PluginSignatureStatus.Mismatch);
    }

    [Fact]
    public void The_OpenSSL_signature_reports_a_changed_build_floor_with_the_manifest_reason()
    {
        var root = JsonNode.Parse(MlDsaVector.ManifestJson)!.AsObject();
        root["builds"]![0]!["minSdkVersion"] = "1.3.0";

        PluginSignatureVerifier.VerifyBuild(MlDsaVector.PublicKeyBase64, MlDsaVector.Digest, root.ToJsonString(), "net11.0", MlDsaVector.SignatureBase64)
            .Status.Should().Be(PluginSignatureStatus.ManifestMismatch);
    }

    [Fact]
    public void The_constants_match_the_ML_DSA_65_sizes()
    {
        PluginSignatureVerifier.PublicKeyLength.Should().Be(MLDsaAlgorithm.MLDsa65.PublicKeySizeInBytes);
        PluginSignatureVerifier.SignatureLength.Should().Be(MLDsaAlgorithm.MLDsa65.SignatureSizeInBytes);
        PluginSignatureVerifier.SignatureBase64Length.Should().Be(SignBuild(Digest).Length);
    }
}
