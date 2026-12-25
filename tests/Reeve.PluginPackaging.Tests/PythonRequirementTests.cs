using System.Text.Json.Nodes;
using AwesomeAssertions;
using Reeve.PluginPackaging.Tests.Declarations;
using Xunit;

namespace Reeve.PluginPackaging.Tests;

public sealed class PythonRequirementTests
{
    private const string Hash = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    private const string Native = "linux-x64";
    private const string Assembly = "net11.0";

    private static PluginManifestDocument Read(string? python, string target = Native)
    {
        var isNative = target == Native;
        var manifest = new JsonObject
        {
            ["pluginTypeId"] = "demo",
            ["displayName"] = "Demo",
            ["version"] = "1.2.3",
            [isNative ? "executable" : "dllAssetName"] = isNative ? "demo-plugin" : "Demo.dll",
            ["builds"] = new JsonArray(new JsonObject { ["sha256"] = Hash, [isNative ? "runtimeIdentifier" : "targetFramework"] = target }),
        };
        if (python is not null) manifest["python"] = JsonNode.Parse(python);
        return PluginManifestReader.Read(manifest.ToJsonString(), new RecordingDeploymentRule().RefuseDeployment);
    }

    private static NativePluginFile Describe(PluginManifestDocument manifest) =>
        new(manifest.PluginTypeId, manifest.Version, manifest.Executable!, DeclarationSamples.Of(null)) { Python = manifest.Python };

    [Theory]
    [InlineData("""{"versions":["3.9","3.14"]}""", "Python 3.9, 3.14")]
    [InlineData("""{"versions":["3.10","3.11","3.12","3.13","3.14","3.15","3.16","3.17"]}""", "Python 3.10, 3.11, 3.12, 3.13, 3.14, 3.15, 3.16, 3.17")]
    [InlineData("""{"minimum":"3.13"}""", "Python 3.13 or later")]
    public void Both_forms_read_from_a_manifest_and_go_through_the_file_of_a_build_unchanged(string python, string text)
    {
        var manifest = Read(python);

        manifest.Python!.ToString().Should().Be(text);
        var file = Describe(manifest).ToJson();
        JsonNode.DeepEquals(JsonNode.Parse(file)!["python"], JsonNode.Parse(python)).Should().BeTrue();
        NativePluginFile.Parse(file).Python.Should().Be(manifest.Python);
    }

    [Fact]
    public void A_manifest_and_a_file_without_the_member_need_no_Python()
    {
        var manifest = Read(null);
        var file = Describe(manifest).ToJson();

        manifest.Python.Should().BeNull();
        JsonNode.Parse(file)!.AsObject().ContainsKey("python").Should().BeFalse();
        NativePluginFile.Parse(file).Python.Should().BeNull();
    }

    [Theory]
    [InlineData("""{"versions":["3.13","3.15"]}""", "3.13.9", true)]
    [InlineData("""{"versions":["3.13","3.15"]}""", "3.15", true)]
    [InlineData("""{"versions":["3.13","3.15"]}""", "3.14.2", false)]
    [InlineData("""{"versions":["3.13","3.15"]}""", "3.16.0", false)]
    [InlineData("""{"minimum":"3.13"}""", "3.12.11", false)]
    [InlineData("""{"minimum":"3.13"}""", "3.13", true)]
    [InlineData("""{"minimum":"3.13"}""", "3.13.0", true)]
    [InlineData("""{"minimum":"3.9"}""", "3.16.1", true)]
    public void It_includes_the_listed_versions_or_every_version_from_the_minimum_whatever_the_patch(string python, string version, bool included) =>
        Read(python).Python!.Includes(Version.Parse(version)).Should().Be(included);

    [Theory]
    [InlineData("""{"versions":["3.14"],"minimum":"3.14"}""", "exactly one of")]
    [InlineData("{}", "exactly one of")]
    [InlineData("null", "must be an object")]
    [InlineData("\"3.14\"", "must be an object")]
    [InlineData("""{"versions":"3.14"}""", "list one to 8 versions")]
    [InlineData("""{"versions":[]}""", "list one to 8 versions")]
    [InlineData("""{"versions":["3.10","3.11","3.12","3.13","3.14","3.15","3.16","3.17","3.18"]}""", "list one to 8 versions")]
    [InlineData("""{"versions":["3.15","3.14"]}""", "ascending")]
    [InlineData("""{"versions":["3.10","3.9"]}""", "ascending")]
    [InlineData("""{"versions":["3.14","3.14"]}""", "ascending")]
    [InlineData("""{"versions":["3.14","2.7"]}""", "form '3.N'")]
    [InlineData("""{"versions":[3.14]}""", "form '3.N'")]
    [InlineData("""{"minimum":"4.0"}""", "form '3.N'")]
    [InlineData("""{"minimum":"3"}""", "form '3.N'")]
    [InlineData("""{"minimum":"3.14.2"}""", "form '3.N'")]
    [InlineData("""{"minimum":"3.014"}""", "form '3.N'")]
    [InlineData("""{"minimum":"3.99999999999"}""", "form '3.N'")]
    [InlineData("""{"minimum":">=3.14"}""", "form '3.N'")]
    [InlineData("""{"minimum":"3.14\n"}""", "form '3.N'")]
    [InlineData("""{"minimum":null}""", "form '3.N'")]
    [InlineData("""{"minimum":"3.14"}""", "requires an 'executable'", Assembly)]
    public void A_requirement_that_is_not_well_formed_is_refused(string python, string problem, string target = Native)
    {
        var refusal = FluentActions.Invoking(() => Read(python, target)).Should().Throw<PluginManifestException>().Which;

        refusal.Reason.Should().Be(PluginManifestReasons.InvalidManifest);
        refusal.Message.Should().Contain("'python").And.Contain(problem);
    }

    [Fact]
    public void An_unknown_member_inside_it_is_passed_over() =>
        Read("""{"minimum":"3.14","implementation":{"name":"cpython"}}""").Python.Should().Be(Read("""{"minimum":"3.14"}""").Python);
}
