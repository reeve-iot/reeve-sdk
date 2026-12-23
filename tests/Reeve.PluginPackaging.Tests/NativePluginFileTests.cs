using System.Text.Json.Nodes;
using AwesomeAssertions;
using Reeve.PluginPackaging.Declarations;
using Reeve.PluginPackaging.Tests.Declarations;
using Xunit;

namespace Reeve.PluginPackaging.Tests;

public sealed class NativePluginFileTests
{
    private static NativePluginFile Sample() => new(
        "demo", "1.2.3", "demo-plugin",
        DeclarationSamples.Of(DeclarationSamples.Factory(permissions: [], deviceTypes: [], hosts: []), [DeclarationSamples.Block("demo.alpha")]));

    private static PluginManifestException Refusal(string json) =>
        FluentActions.Invoking(() => NativePluginFile.Parse(json)).Should().Throw<PluginManifestException>().Which;

    [Fact]
    public void A_written_file_marks_the_build_and_reads_back_the_same()
    {
        var directory = Directory.CreateTempSubdirectory("native-file-").FullName;
        NativePluginFile.IsIn(directory).Should().BeFalse();

        Sample().WriteTo(directory);

        NativePluginFile.IsIn(directory).Should().BeTrue();
        var read = NativePluginFile.ReadFrom(directory);
        (read.PluginTypeId, read.Version, read.Executable).Should().Be(("demo", "1.2.3", "demo-plugin"));
        PluginDeclarations.FirstDifference(Sample().Declared, read.Declared).Should().BeNull();
    }

    [Theory]
    [InlineData("schemaVersion")]
    [InlineData("pluginTypeId")]
    [InlineData("version")]
    [InlineData("executable")]
    [InlineData("declared")]
    public void A_file_without_one_of_its_members_is_refused_with_its_name(string member)
    {
        var file = JsonNode.Parse(Sample().ToJson())!.AsObject();
        file.Remove(member);

        Refusal(file.ToJsonString()).Message.Should().Contain(member);
    }

    [Fact]
    public void A_file_with_an_invalid_declaration_is_refused_as_such()
    {
        var file = JsonNode.Parse(Sample().ToJson())!.AsObject();
        file["declared"]!.AsObject().Remove("parts");

        Refusal(file.ToJsonString()).Reason.Should().Be(PluginManifestReasons.InvalidDeclaration);
    }

    [Theory]
    [InlineData("nonsense")]
    [InlineData("[]")]
    public void A_file_that_is_no_object_is_refused(string json) =>
        Refusal(json).Reason.Should().Be(PluginManifestReasons.InvalidManifest);

    [Fact]
    public void Text_that_is_not_Unicode_is_refused() =>
        Refusal(Sample().ToJson().Replace("\"demo\"", "\"\\ud800\"", StringComparison.Ordinal)).Reason.Should().Be(PluginManifestReasons.InvalidManifest);

    [Fact]
    public void A_file_larger_than_a_manifest_may_be_is_refused()
    {
        var directory = Directory.CreateTempSubdirectory("native-file-").FullName;
        File.WriteAllText(Path.Combine(directory, NativePluginFile.FileName), Sample().ToJson() + new string(' ', 1024 * 1024));

        FluentActions.Invoking(() => NativePluginFile.ReadFrom(directory)).Should().Throw<PluginManifestException>().WithMessage("*larger than*");
    }

    [Fact]
    public void An_executable_outside_the_build_is_refused() =>
        Refusal((Sample() with { Executable = "../demo" }).ToJson()).Message.Should().Contain("executable");
}
