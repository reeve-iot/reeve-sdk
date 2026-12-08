using System.Security.Cryptography;
using System.Text;
using AwesomeAssertions;
using Xunit;

namespace Reeve.PluginPackaging.Tests;

public sealed class PluginSignatureVerifierTests : IDisposable
{
    private const string Digest = "0f1e2d3c4b5a69788796a5b4c3d2e1f00f1e2d3c4b5a69788796a5b4c3d2e1f0";
    private readonly MLDsa key = MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa65);

    public void Dispose() => key.Dispose();

    private string PublicKey => Convert.ToBase64String(key.ExportMLDsaPublicKey());

    private string SignBuild(string digest) => Convert.ToBase64String(key.SignData(PluginBuildDigest.Payload(digest)));

    [Fact]
    public void ML_DSA_is_available_on_the_platform_that_runs_the_signature_tests()
    {
        MLDsa.IsSupported.Should().BeTrue("the signature tests need OpenSSL 3.5 or newer; run them on a runner that has it");
        PluginSignatureVerifier.IsSupported.Should().BeTrue();
    }

    [Fact]
    public void A_signature_over_the_build_payload_verifies_with_the_matching_public_key()
    {
        var result = PluginSignatureVerifier.VerifyBuild(PublicKey, Digest, SignBuild(Digest));

        result.IsValid.Should().BeTrue(result.Message);
        result.Status.Should().Be(PluginSignatureStatus.Valid);
    }

    [Fact]
    public void A_tampered_digest_does_not_verify()
    {
        var signature = SignBuild(Digest);

        var result = PluginSignatureVerifier.VerifyBuild(PublicKey, Digest[..^1] + "1", signature);

        result.Status.Should().Be(PluginSignatureStatus.Mismatch);
        result.IsValid.Should().BeFalse();
    }

    [Fact]
    public void A_signature_over_a_bare_digest_without_the_build_prefix_does_not_verify_as_a_build()
    {
        var bare = Convert.ToBase64String(key.SignData(Encoding.UTF8.GetBytes(Digest)));

        PluginSignatureVerifier.VerifyBuild(PublicKey, Digest, bare).Status.Should().Be(PluginSignatureStatus.Mismatch);
    }

    [Fact]
    public void A_tampered_signature_does_not_verify()
    {
        var bytes = key.SignData(PluginBuildDigest.Payload(Digest));
        bytes[100] ^= 0x01;

        PluginSignatureVerifier.VerifyBuild(PublicKey, Digest, Convert.ToBase64String(bytes)).Status.Should().Be(PluginSignatureStatus.Mismatch);
    }

    [Fact]
    public void Another_key_does_not_verify_the_signature()
    {
        using var other = MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa65);

        var result = PluginSignatureVerifier.VerifyBuild(Convert.ToBase64String(other.ExportMLDsaPublicKey()), Digest, SignBuild(Digest));

        result.Status.Should().Be(PluginSignatureStatus.Mismatch);
    }

    [Fact]
    public void A_signature_over_a_single_file_hash_verifies_and_is_not_a_build_signature()
    {
        var signature = Convert.ToBase64String(key.SignData(PluginBuildDigest.SingleFilePayload(Digest)));

        PluginSignatureVerifier.VerifySingleFile(PublicKey, Digest, signature).IsValid.Should().BeTrue();
        PluginSignatureVerifier.VerifyBuild(PublicKey, Digest, signature).Status.Should().Be(PluginSignatureStatus.Mismatch);
    }

    [Fact]
    public void A_signature_made_with_a_context_does_not_verify()
    {
        var signature = Convert.ToBase64String(key.SignData(PluginBuildDigest.Payload(Digest), "reeve"u8.ToArray()));

        PluginSignatureVerifier.VerifyBuild(PublicKey, Digest, signature).Status.Should().Be(PluginSignatureStatus.Mismatch);
    }

    [Fact]
    public void An_Ed25519_shaped_signature_is_refused_by_length()
    {
        var result = PluginSignatureVerifier.VerifyBuild(PublicKey, Digest, Convert.ToBase64String(new byte[64]));

        result.Status.Should().Be(PluginSignatureStatus.InvalidSignature);
        result.Message.Should().Contain("3309").And.Contain("64");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not base64 !!")]
    public void An_empty_or_malformed_signature_is_refused(string signature)
    {
        PluginSignatureVerifier.VerifyBuild(PublicKey, Digest, signature).Status.Should().Be(PluginSignatureStatus.InvalidSignature);
    }

    [Fact]
    public void A_truncated_signature_is_refused()
    {
        var signature = SignBuild(Digest);

        PluginSignatureVerifier.VerifyBuild(PublicKey, Digest, signature[..^8]).Status.Should().Be(PluginSignatureStatus.InvalidSignature);
    }

    [Fact]
    public void An_Ed25519_shaped_public_key_is_refused_by_length()
    {
        var result = PluginSignatureVerifier.VerifyBuild(Convert.ToBase64String(new byte[32]), Digest, SignBuild(Digest));

        result.Status.Should().Be(PluginSignatureStatus.InvalidPublicKey);
        result.Message.Should().Contain("1952").And.Contain("32");
    }

    [Theory]
    [InlineData("")]
    [InlineData("%%%")]
    public void An_empty_or_malformed_public_key_is_refused(string publicKey)
    {
        PluginSignatureVerifier.VerifyBuild(publicKey, Digest, SignBuild(Digest)).Status.Should().Be(PluginSignatureStatus.InvalidPublicKey);
    }

    [Fact]
    public void An_all_zero_public_key_does_not_verify()
    {
        var result = PluginSignatureVerifier.VerifyBuild(Convert.ToBase64String(new byte[PluginSignatureVerifier.PublicKeyLength]), Digest, SignBuild(Digest));

        result.IsValid.Should().BeFalse();
    }

    [Fact]
    public void The_constants_match_the_ML_DSA_65_sizes()
    {
        PluginSignatureVerifier.PublicKeyLength.Should().Be(MLDsaAlgorithm.MLDsa65.PublicKeySizeInBytes);
        PluginSignatureVerifier.SignatureLength.Should().Be(MLDsaAlgorithm.MLDsa65.SignatureSizeInBytes);
        PluginSignatureVerifier.SignatureBase64Length.Should().Be(SignBuild(Digest).Length);
    }
}
