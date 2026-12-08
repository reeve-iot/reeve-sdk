using Xunit;
using AwesomeAssertions;

namespace Reeve.PluginPackaging.Tests;

public sealed class PluginManifestReaderBuildsTests
{
    private const string Floor = "\",\"minSdkVersion\":\"1.4.0\"";
    private const string Hash = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";

    private static string Build(string framework) =>
        $$"""{"targetFramework":"{{framework}}","sha256":"{{Hash}}","minSdkVersion":"1.4.0"}""";

    private static string Manifest(string tail, string loader = "\"dllAssetName\": \"Acme.dll\"") => $$"""
    {
      "pluginTypeId": "acme.thing",
      "version": "1.0.0",
      "displayName": "Acme",
      {{loader}},
      "capabilities": ["output"],
      {{tail}}
    }
    """;

    private static Func<PluginManifestDocument> Parse(string tail, string loader = "\"dllAssetName\": \"Acme.dll\"") =>
        () => PluginManifestReader.Read(Manifest(tail, loader), new RecordingDeploymentRule().RefuseDeployment);

    [Fact]
    public void A_list_manifest_parses_with_its_builds_and_no_top_level_hash_signature_or_floor()
    {
        var manifest = Parse($"\"builds\": [{Build("net10.0")},{Build("net11.0")}]")();

        manifest.Builds.Should().NotBeNull();
        manifest.Builds!.Select(b => b.TargetFramework).Should().Equal("net10.0", "net11.0");
        manifest.Sha256.Should().BeEmpty("a list has one hash per build, never one for the release");
        manifest.Signature.Should().BeNull();
        manifest.SdkFloor.Should().BeNull();
        manifest.Builds.Should().OnlyContain(b => b.SdkFloor == new SemVer(1, 4, 0));
    }

    [Fact]
    public void A_flat_manifest_still_requires_its_top_level_sha256_and_declares_no_builds()
    {
        var flat = Parse($"\"sha256\": \"{Hash}\", \"minSdkVersion\": \"1.4.0\"")();
        flat.Builds.Should().BeNull();
        flat.Sha256.Should().Be(Hash);
        flat.SdkFloor.Should().Be(new SemVer(1, 4, 0));

        Parse("\"minSdkVersion\": \"1.4.0\"").Should().Throw<PluginManifestException>()
            .Which.Reason.Should().Be("invalid_manifest");
    }

    [Theory]
    [InlineData("\"builds\": []")]
    [InlineData("\"builds\": {}")]
    [InlineData("\"builds\": [{\"targetFramework\":\"net10\",\"sha256\":\"" + Hash + Floor + "}]")]
    [InlineData("\"builds\": [{\"targetFramework\":\"net10.0\",\"sha256\":\"" + Hash + Floor + "},{\"targetFramework\":\"net10.0\",\"sha256\":\"" + Hash + Floor + "}]")]
    [InlineData("\"builds\": [{\"targetFramework\":\"net10.0\",\"sha256\":\"" + Hash + "\",\"signature\":\"c2ln\",\"minSdkVersion\":\"1.4.0\"},{\"targetFramework\":\"net11.0\",\"sha256\":\"" + Hash + Floor + "}]")]
    [InlineData("\"sha256\": \"" + Hash + "\", \"builds\": [{\"targetFramework\":\"net10.0\",\"sha256\":\"" + Hash + Floor + "}]")]
    [InlineData("\"minSdkVersion\": \"1.4.0\", \"builds\": [{\"targetFramework\":\"net10.0\",\"sha256\":\"" + Hash + Floor + "}]")]
    [InlineData("\"minBackendVersion\": \"1.0.0\", \"builds\": [{\"targetFramework\":\"net10.0\",\"sha256\":\"" + Hash + Floor + "}]")]
    [InlineData("\"builds\": [{\"targetFramework\":\"net10.0\",\"sha256\":\"" + Hash + Floor + ",\"minBackendVersion\":\"2.0.0\"}]")]
    [InlineData("\"builds\": [{\"targetFramework\":\"net10.0\",\"sha256\":\"" + Hash + "\",\"minSdkVersion\":\"soon\"}]")]
    [InlineData("\"compatibility\": {\"minAppVersion\":\"1.0.0\"}, \"builds\": [{\"targetFramework\":\"net10.0\",\"sha256\":\"" + Hash + Floor + "}]")]
    public void An_invalid_builds_declaration_is_refused_as_invalid_build_with_its_detail(string tail)
    {
        var thrown = Parse(tail).Should().Throw<PluginManifestException>().Which;

        thrown.Reason.Should().Be("invalid_build");
        thrown.Message.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public void A_build_with_no_floor_field_reads_without_a_floor_so_the_host_refuses_it_as_floor_missing()
    {
        var manifest = Parse($"\"builds\": [{{\"targetFramework\":\"net10.0\",\"sha256\":\"{Hash}\"}}]")();

        manifest.Builds!.Single().SdkFloor.Should().BeNull();
    }

    [Fact]
    public void A_pre_split_build_with_only_minBackendVersion_reads_so_the_host_can_refuse_it_as_floor_missing()
    {
        var manifest = Parse(
            $"\"builds\": [{{\"targetFramework\":\"net10.0\",\"sha256\":\"{Hash}\",\"minBackendVersion\":\"2.17.0\"}}]")();

        manifest.Builds!.Single().SdkFloor.Should().BeNull();
    }

    [Fact]
    public void A_pre_split_flat_manifest_with_only_minBackendVersion_reads_without_a_floor()
    {
        var flat = Parse($"\"sha256\": \"{Hash}\", \"minBackendVersion\": \"2.17.0\"")();

        flat.SdkFloor.Should().BeNull();
    }

    [Theory]
    [InlineData("")]
    [InlineData(", \"compatibility\": {\"minAppVersion\": \"1.0.0\"}")]
    [InlineData(", \"minBackendVersion\": \"2.17.0\"")]
    public void A_flat_manifest_without_minSdkVersion_reads_without_a_floor(string floorFields)
    {
        Parse($"\"sha256\": \"{Hash}\"{floorFields}")().SdkFloor.Should().BeNull();
    }

    [Theory]
    [InlineData(", \"minSdkVersion\": \"soon\"")]
    [InlineData(", \"minSdkVersion\": 5")]
    [InlineData(", \"minSdkVersion\": \"1.4.0\", \"minBackendVersion\": \"2.17.0\"")]
    [InlineData(", \"minSdkVersion\": \"1.4.0\", \"compatibility\": {\"maxAppVersion\": \"2.0.0\"}")]
    public void A_flat_manifest_with_a_malformed_or_doubled_floor_is_refused_as_invalid_manifest(string floorFields)
    {
        var thrown = Parse($"\"sha256\": \"{Hash}\"{floorFields}").Should().Throw<PluginManifestException>().Which;

        thrown.Reason.Should().Be("invalid_manifest");
        thrown.Message.Should().Contain("minSdkVersion");
    }

    [Fact]
    public void Builds_on_a_wasm_manifest_is_refused_as_invalid_build()
    {
        var wasm = "\"loader\": \"wasm\", \"moduleAssetName\": \"m.wasm\", \"abiVersion\": \"1.0\"";

        Parse($"\"sha256\": \"{Hash}\", \"builds\": [{Build("net10.0")}]", wasm).Should()
            .Throw<PluginManifestException>().Which.Reason.Should().Be("invalid_build");
    }
}
