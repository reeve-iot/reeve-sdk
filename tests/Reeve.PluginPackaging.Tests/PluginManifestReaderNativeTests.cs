using System.Text.Json.Nodes;
using AwesomeAssertions;
using Xunit;

namespace Reeve.PluginPackaging.Tests;

public sealed class PluginManifestReaderNativeTests
{
    private const string Hash = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";

    private static JsonObject Build(string? runtimeIdentifier, string? targetFramework = null)
    {
        var build = new JsonObject { ["sha256"] = Hash, ["minSdkVersion"] = "1.14.0" };
        if (runtimeIdentifier is not null) build["runtimeIdentifier"] = runtimeIdentifier;
        if (targetFramework is not null) build["targetFramework"] = targetFramework;
        return build;
    }

    private static JsonObject Manifest(params JsonNode[] builds) => new()
    {
        ["pluginTypeId"] = "acme.native",
        ["displayName"] = "Acme",
        ["version"] = "1.0.0",
        ["executable"] = "acme",
        ["builds"] = new JsonArray(builds),
    };

    private static PluginManifestDocument Read(JsonObject manifest) =>
        PluginManifestReader.Read(manifest.ToJsonString(), new RecordingDeploymentRule().RefuseDeployment);

    private static PluginManifestException Refusal(JsonObject manifest) =>
        FluentActions.Invoking(() => Read(manifest)).Should().Throw<PluginManifestException>().Which;

    [Fact]
    public void A_manifest_with_an_executable_reads_with_a_build_per_platform()
    {
        var manifest = Read(Manifest(Build("linux-x64"), Build("linux-arm64")));

        manifest.Executable.Should().Be("acme");
        manifest.EntryFileName.Should().Be("acme");
        manifest.DllAssetName.Should().BeNull();
        manifest.Builds!.Select(build => build.RuntimeIdentifier).Should().Equal("linux-x64", "linux-arm64");
        manifest.Builds!.Select(build => build.Target).Should().Equal("linux-x64", "linux-arm64");
        manifest.Builds.Should().OnlyContain(build =>
            build.TargetFramework == null && build.FrameworkMajor == null && build.SdkFloor == new SemVer(1, 14, 0));
    }

    [Theory]
    [InlineData("linux-musl-x64")]
    [InlineData("win-x64")]
    [InlineData("Linux-X64")]
    [InlineData("")]
    public void A_platform_other_than_the_accepted_ones_is_refused(string runtimeIdentifier)
    {
        var refusal = Refusal(Manifest(Build(runtimeIdentifier)));

        refusal.Reason.Should().Be(PluginManifestReasons.InvalidBuild);
        refusal.Message.Should().Contain("linux-x64, linux-arm64");
    }

    [Fact]
    public void Two_builds_for_one_platform_are_refused() =>
        Refusal(Manifest(Build("linux-x64"), Build("linux-x64"))).Message.Should().Contain("Two builds declare runtimeIdentifier 'linux-x64'");

    [Fact]
    public void A_manifest_that_mixes_platforms_and_frameworks_is_refused() =>
        Refusal(Manifest(Build("linux-x64"), Build(null, "net11.0"))).Reason.Should().Be(PluginManifestReasons.InvalidBuild);

    [Fact]
    public void A_build_with_both_a_platform_and_a_framework_is_refused() =>
        Refusal(Manifest(Build("linux-x64", "net11.0"))).Message.Should().Contain("both a 'targetFramework' and a 'runtimeIdentifier'");

    [Fact]
    public void An_executable_with_framework_builds_is_refused() =>
        Refusal(Manifest(Build(null, "net11.0"))).Message.Should().Contain("requires builds with a 'runtimeIdentifier'");

    [Fact]
    public void An_assembly_with_platform_builds_is_refused()
    {
        var manifest = Manifest(Build("linux-x64"));
        manifest.Remove("executable");
        manifest["dllAssetName"] = "Acme.dll";

        Refusal(manifest).Message.Should().Contain("requires builds with a 'targetFramework'");
    }

    [Fact]
    public void An_executable_beside_an_assembly_is_refused()
    {
        var manifest = Manifest(Build("linux-x64"));
        manifest["dllAssetName"] = "Acme.dll";

        Refusal(manifest).Message.Should().Contain("exclude each other");
    }

    [Fact]
    public void An_executable_without_a_list_of_builds_is_refused()
    {
        var manifest = Manifest();
        manifest.Remove("builds");
        manifest["sha256"] = Hash;
        manifest["minSdkVersion"] = "1.14.0";

        Refusal(manifest).Message.Should().Contain("requires 'builds'");
    }

    [Fact]
    public void An_executable_with_a_deployment_is_refused()
    {
        var manifest = Manifest(Build("linux-x64"));
        manifest["deployment"] = new JsonObject();

        Refusal(manifest).Message.Should().Contain("cannot deploy workloads");
    }

    [Theory]
    [InlineData("bin/acme")]
    [InlineData("..")]
    [InlineData(".hidden")]
    [InlineData("a b")]
    [InlineData("acme\n")]
    [InlineData("")]
    public void An_executable_that_is_not_a_plain_file_name_is_refused(string executable)
    {
        var manifest = Manifest(Build("linux-x64"));
        manifest["executable"] = executable;

        Refusal(manifest).Reason.Should().Be(PluginManifestReasons.InvalidAssetName);
    }

    [Fact]
    public void An_executable_that_is_not_text_is_refused()
    {
        var manifest = Manifest(Build("linux-x64"));
        manifest["executable"] = null;

        Refusal(manifest).Reason.Should().Be(PluginManifestReasons.InvalidManifest);
    }
}
