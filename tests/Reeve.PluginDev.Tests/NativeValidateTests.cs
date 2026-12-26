using System.Text.Json;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using Reeve.PluginDev.TestSupport;
using Reeve.PluginPackaging;
using Reeve.Tests.Shared;

namespace Reeve.PluginDev.Tests;

[Collection("Console")]
public sealed class NativeValidateTests
{
    private readonly NativePluginSource plugin = new();

    private async Task RejectsAsync(string code, string detail, params string[] arguments)
    {
        var result = await NativePluginSource.ValidateAsync(plugin.ManifestPath, arguments.Length == 0 ? plugin.BothBuilds : arguments);

        result.ExitCode.Should().Be(3);
        var failure = JsonElement.Parse(result.Output);
        failure.GetProperty("Code").GetString().Should().Be(code);
        failure.GetProperty("Details")[0].GetString().Should().Contain(detail);
    }

    [Fact]
    public async Task A_source_manifest_with_its_builds_is_valid() =>
        (await NativePluginSource.ValidateAsync(plugin.ManifestPath, plugin.BothBuilds)).ExitCode.Should().Be(0);

    [Fact]
    public Task A_build_that_the_host_cannot_start_is_rejected()
    {
        File.WriteAllBytes(Path.Combine(plugin.BuildOf("linux-x64"), NativePluginSource.Executable), NativePrograms.ForPlugin("linux-arm64"));

        return RejectsAsync("preflight_native_build_invalid", "another architecture");
    }

    [Fact]
    public Task A_missing_executable_is_rejected()
    {
        File.Delete(Path.Combine(plugin.BuildOf("linux-x64"), NativePluginSource.Executable));

        return RejectsAsync("preflight_native_build_invalid", "has no file 'acme-lamp'");
    }

    [Fact]
    public Task A_manifest_without_a_declaration_is_rejected()
    {
        plugin.Edit(manifest => manifest.Remove("declared"));

        return RejectsAsync("declaration_missing", "requires a 'declared' section");
    }

    [Fact]
    public Task A_declaration_the_install_refuses_is_rejected()
    {
        plugin.Edit(manifest => manifest["declared"]!["factory"]!["requestedPermissions"] = new JsonArray("nonsense"));

        return RejectsAsync("invalid_declaration", "nonsense");
    }

    [Theory]
    [InlineData("acme-lamp.pdb", "leaves *.pdb files out")]
    [InlineData("assets/reeve-plugin.json", "'assets/reeve-plugin.json'")]
    [InlineData("Reeve-Plugin.json", "'Reeve-Plugin.json'")]
    public async Task A_file_that_the_host_drops_or_refuses_is_rejected(string path, string detail)
    {
        var file = Path.Combine(plugin.BuildOf("linux-x64"), path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        await File.WriteAllTextAsync(file, "{}");

        await RejectsAsync("preflight_native_build_invalid", detail);
        var packed = await plugin.PackAsync();
        packed.ExitCode.Should().NotBe(0);
        packed.Error.Should().Contain(detail);
    }

    [Fact]
    public async Task A_declaration_that_names_nothing_is_rejected()
    {
        plugin.Edit(manifest =>
        {
            manifest["declared"]!["factory"] = null;
            manifest["declared"]!["parts"]!["blocks"] = new JsonArray();
        });

        await RejectsAsync("invalid_declaration", "names no plugin type");
        (await plugin.PackAsync()).Error.Should().Contain("names no plugin type");
    }

    [Fact]
    public Task A_host_token_for_a_field_that_does_not_exist_is_rejected()
    {
        plugin.Edit(manifest =>
        {
            manifest["hosts"] = new JsonArray("config:nosuch:host");
            manifest["declared"]!["factory"]!["requestedHosts"] = new JsonArray("config:nosuch:host");
        });

        return RejectsAsync("invalid_manifest", "UndeclaredField");
    }

    [Theory]
    [InlineData("samples/native-c")]
    [InlineData("samples/native-cpp")]
    [InlineData("languages/rust/example")]
    public async Task The_manifest_of_a_sample_is_valid(string sample)
    {
        var root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "Reeve.Sdk.slnx"))) root = Path.GetDirectoryName(root)!;
        var manifest = Path.Combine(root, sample, "reeve-plugin.json");
        var executable = JsonNode.Parse(await File.ReadAllTextAsync(manifest))!["executable"]!.GetValue<string>();
        foreach (var platform in new[] { "linux-x64", "linux-arm64" })
            await File.WriteAllBytesAsync(Path.Combine(plugin.BuildOf(platform), executable), NativePrograms.ForPlugin(platform));

        (await NativePluginSource.ValidateAsync(manifest, plugin.BothBuilds)).ExitCode.Should().Be(0);
    }

    [Theory]
    [InlineData("2.0.0", "sdk_major_mismatch")]
    [InlineData("1.99.0", "sdk_too_old")]
    [InlineData(null, "sdk_floor_missing")]
    public Task A_floor_the_provided_sdk_does_not_meet_is_rejected(string? floor, string code)
    {
        plugin.Edit(manifest =>
        {
            manifest.Remove("minSdkVersion");
            if (floor is not null) manifest["minSdkVersion"] = floor;
        });

        return RejectsAsync(code, "SDK");
    }

    [Fact]
    public Task A_plugin_type_id_the_host_refuses_is_rejected()
    {
        plugin.Edit(manifest => manifest["pluginTypeId"] = "acme/lamp");

        return RejectsAsync("preflight_unroutable_plugin_type_id", "acme/lamp");
    }

    [Fact]
    public async Task A_packed_manifest_is_judged_against_the_builds_it_declares()
    {
        (await plugin.PackWithAsync("--build", $"linux-x64={plugin.BuildOf("linux-x64")}", "--unsigned")).ExitCode.Should().Be(0);
        File.Copy(Path.Combine(plugin.Output, "reeve-plugin.json"), plugin.ManifestPath, overwrite: true);
        var program = Path.Combine(plugin.PackedBuildOf("linux-x64"), NativePluginSource.Executable);
        await File.WriteAllBytesAsync(program, NativePrograms.AtFixedAddress("linux-x64"));

        await RejectsAsync("preflight_native_build_invalid", "SHA-256 differs", "--build", $"linux-x64={plugin.PackedBuildOf("linux-x64")}");
        await RejectsAsync("preflight_native_build_invalid", "declares no linux-arm64 build", "--build", $"linux-arm64={plugin.BuildOf("linux-arm64")}");
    }

    [Fact]
    public Task A_source_build_that_already_has_the_describing_file_is_rejected()
    {
        File.WriteAllText(Path.Combine(plugin.BuildOf("linux-x64"), NativePluginFile.FileName), "{}");

        return RejectsAsync("preflight_native_build_invalid", "which pack writes");
    }

    private async Task<string> PackedX64Async()
    {
        (await plugin.PackWithAsync("--build", $"linux-x64={plugin.BuildOf("linux-x64")}", "--unsigned")).ExitCode.Should().Be(0);
        File.Copy(Path.Combine(plugin.Output, "reeve-plugin.json"), plugin.ManifestPath, overwrite: true);
        return plugin.PackedBuildOf("linux-x64");
    }

    [Fact]
    public async Task A_packed_build_without_a_readable_describing_file_is_rejected()
    {
        var build = await PackedX64Async();
        var describing = Path.Combine(build, NativePluginFile.FileName);

        await File.WriteAllTextAsync(describing, "{");
        await RejectsAsync("preflight_native_build_invalid", "The linux-x64 build: reeve-native.json cannot be read", "--build", $"linux-x64={build}");

        File.Delete(describing);
        await RejectsAsync("preflight_native_build_invalid", "The linux-x64 build has no 'reeve-native.json'", "--build", $"linux-x64={build}");
    }

    [Theory]
    [InlineData("pluginTypeId", "\"acme-other\"", "pluginTypeId")]
    [InlineData("version", "\"1.0.1\"", "version")]
    [InlineData("executable", "\"acme-other\"", "executable")]
    [InlineData("declared.factory.description", "\"Another text.\"", "declared.factory.description")]
    public async Task A_packed_build_that_describes_another_plugin_than_the_manifest_is_rejected(string member, string value, string difference)
    {
        var build = await PackedX64Async();
        var describing = Path.Combine(build, NativePluginFile.FileName);
        var file = JsonNode.Parse(await File.ReadAllTextAsync(describing))!;
        var path = member.Split('.');
        path[..^1].Aggregate(file, (node, name) => node[name]!)[path[^1]] = JsonNode.Parse(value);
        await File.WriteAllTextAsync(describing, file.ToJsonString());

        await RejectsAsync("preflight_native_build_invalid", $"differs from the manifest at {difference}.", "--build", $"linux-x64={build}");
    }

    [Fact]
    public async Task Builds_for_a_net_manifest_and_an_unknown_platform_are_usage_errors()
    {
        (await NativePluginSource.ValidateAsync(plugin.ManifestPath, "--build", "win-x64=.")).ExitCode.Should().Be(2);

        plugin.Edit(manifest => manifest.Remove("executable"));
        (await NativePluginSource.ValidateAsync(plugin.ManifestPath, plugin.BothBuilds)).ExitCode.Should().Be(2);
    }
}
