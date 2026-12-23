using System.Formats.Tar;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using Reeve.PluginDev.TestSupport;
using Reeve.PluginPackaging;
using Reeve.PluginPackaging.Declarations;
using Reeve.Tests.Shared;

namespace Reeve.PluginDev.Tests;

[Collection("Console")]
public sealed class NativePackTests
{
    private readonly NativePluginSource plugin = new();

    private string PackedManifest => Path.Combine(plugin.Output, "reeve-plugin.json");

    private async Task RefusesAsync(string reason, params string[] arguments)
    {
        var result = arguments.Length == 0 ? await plugin.PackAsync() : await plugin.PackWithAsync(arguments);

        result.ExitCode.Should().Be(1);
        result.Error.Should().Contain(reason);
        Directory.Exists(plugin.Output).Should().BeFalse();
    }

    private void AddToX64(string path, byte[] content)
    {
        var file = Path.Combine(plugin.BuildOf("linux-x64"), path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, content);
    }

    [Fact]
    public async Task A_signed_package_with_both_platforms_reads_validates_and_verifies()
    {
        AddToX64("lib/libextra.so", [1, 2, 3]);
        var (keyPath, publicKey) = await PackHarness.CreateKeyAsync(plugin.Root, "release");

        var packed = await plugin.PackAsync("--key", keyPath, "--signed-by", "acme", "--version", "2.1.0");

        packed.ExitCode.Should().Be(0, packed.Error);
        var json = await File.ReadAllTextAsync(PackedManifest);
        var manifest = PluginManifestReader.Read(json, _ => null);
        (manifest.Executable, manifest.Version, manifest.SignedBy).Should().Be((NativePluginSource.Executable, "2.1.0", "acme"));
        manifest.DeclaredProblem.Should().BeNull();
        manifest.Builds!.Select(build => build.RuntimeIdentifier).Should().BeEquivalentTo("linux-x64", "linux-arm64");
        foreach (var build in manifest.Builds!)
        {
            var directory = plugin.PackedBuildOf(build.Target!);
            build.SdkFloor.Should().Be(new SemVer(1, 14, 0));
            build.Sha256.Should().Be(Convert.ToHexStringLower(SHA256.HashData(await File.ReadAllBytesAsync(Path.Combine(directory, NativePluginSource.Executable)))));
            var digest = PluginBuildDigest.Compute(directory, NativePluginSource.Executable).Digest;
            PluginSignatureVerifier.VerifyBuild(publicKey, digest, json, build.Target!, build.Signature!).IsValid.Should().BeTrue();
        }

        var validated = await NativePluginSource.ValidateAsync(PackedManifest,
            "--build", $"linux-x64={plugin.PackedBuildOf("linux-x64")}", "--build", $"linux-arm64={plugin.PackedBuildOf("linux-arm64")}");
        validated.Should().Be((0, "{\"status\":\"ok\"}" + Environment.NewLine));
    }

    [Fact]
    public async Task Every_build_describes_the_plugin_as_the_manifest_does()
    {
        (await plugin.PackAsync()).ExitCode.Should().Be(0);

        var manifest = PluginManifestReader.Read(await File.ReadAllTextAsync(PackedManifest), _ => null);
        foreach (var platform in new[] { "linux-x64", "linux-arm64" })
        {
            var described = NativePluginFile.ReadFrom(plugin.PackedBuildOf(platform));
            (described.PluginTypeId, described.Version, described.Executable).Should().Be(("acme-lamp", "1.0.0", "acme-lamp"));
            PluginDeclarations.FirstDifference(manifest.Declared!, described.Declared).Should().BeNull();
        }
    }

    [Fact]
    public async Task The_layer_holds_a_directory_per_platform_in_which_only_the_executable_is_executable()
    {
        AddToX64("lib/libextra.so", [1, 2, 3]);

        (await plugin.PackAsync()).ExitCode.Should().Be(0);

        await using var layer = File.OpenRead(Path.Combine(plugin.Output, "layer.tar"));
        await using var reader = new TarReader(layer);
        var modes = new Dictionary<string, UnixFileMode>();
        while (await reader.GetNextEntryAsync() is { } entry) modes[entry.Name] = entry.Mode;
        modes.Keys.Should().BeEquivalentTo(
            "linux-arm64/acme-lamp", "linux-arm64/reeve-native.json",
            "linux-x64/acme-lamp", "linux-x64/lib/libextra.so", "linux-x64/reeve-native.json",
            "reeve-plugin.json");
        modes.Where(entry => entry.Value.HasFlag(UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute))
            .Select(entry => entry.Key).Should().BeEquivalentTo("linux-arm64/acme-lamp", "linux-x64/acme-lamp");
    }

    [Fact]
    public async Task One_platform_is_enough_and_a_second_pack_replaces_the_first()
    {
        (await plugin.PackAsync()).ExitCode.Should().Be(0);

        var second = await plugin.PackWithAsync("--build", $"linux-x64={plugin.BuildOf("linux-x64")}", "--unsigned");

        second.ExitCode.Should().Be(0, second.Error);
        Directory.GetFileSystemEntries(plugin.Output).Select(Path.GetFileName)
            .Should().BeEquivalentTo("linux-x64", "reeve-plugin.json", "layer.tar");
    }

    [Fact]
    public async Task An_unsigned_pack_is_reproducible()
    {
        (await plugin.PackAsync()).ExitCode.Should().Be(0);
        var first = await File.ReadAllBytesAsync(Path.Combine(plugin.Output, "layer.tar"));

        (await plugin.PackAsync()).ExitCode.Should().Be(0);

        (await File.ReadAllBytesAsync(Path.Combine(plugin.Output, "layer.tar"))).Should().Equal(first);
    }

    [Fact]
    public async Task A_program_for_another_architecture_is_refused()
    {
        AddToX64(NativePluginSource.Executable, NativePrograms.ForPlugin("linux-arm64"));

        await RefusesAsync("another architecture");
    }

    [Fact]
    public async Task A_program_without_the_host_library_is_refused()
    {
        AddToX64(NativePluginSource.Executable, NativePrograms.WithoutHostLibrary("linux-x64"));

        await RefusesAsync("does not need libreeve.so.1");
    }

    [Fact]
    public async Task A_copy_of_the_host_library_is_refused()
    {
        AddToX64("libreeve.so.1", NativePrograms.HostLibrary("linux-x64"));

        await RefusesAsync("contains 'libreeve.so.1'");
    }

    [Fact]
    public async Task A_link_is_refused_with_its_build_and_name()
    {
        File.CreateSymbolicLink(Path.Combine(plugin.BuildOf("linux-x64"), "libextra.so"), "libextra.so.1");

        await RefusesAsync("The linux-x64 build: The build holds a link, 'libextra.so'");
    }

    [Fact]
    public async Task A_build_that_already_has_the_describing_file_is_refused()
    {
        AddToX64(NativePluginFile.FileName, "{}"u8.ToArray());

        await RefusesAsync("which pack writes");
    }

    private string LinkTo(string target)
    {
        var link = Path.Combine(plugin.Root, "link");
        Directory.CreateSymbolicLink(link, target);
        return link;
    }

    private async Task RefusesToWriteAsync(string output, string build)
    {
        var before = Directory.GetFileSystemEntries(plugin.Root, "*", SearchOption.AllDirectories);

        var result = await plugin.PackWithAsync("--out", output, "--build", $"linux-x64={build}", "--unsigned");

        result.ExitCode.Should().Be(1);
        result.Error.Should().Contain("The output directory").And.Contain("the linux-x64 build");
        Directory.GetFileSystemEntries(plugin.Root, "*", SearchOption.AllDirectories).Should().BeEquivalentTo(before);
    }

    [Fact]
    public async Task An_output_directory_inside_a_build_is_refused()
    {
        var build = plugin.BuildOf("linux-x64");

        await RefusesToWriteAsync(build, build);
        await RefusesToWriteAsync(Path.Combine(build, "packed"), build);
        await RefusesToWriteAsync(Path.Combine(build, "packed") + "/", build + "/");
        await RefusesToWriteAsync(Path.Combine(build, "packed"), LinkTo(build));
        await RefusesToWriteAsync(Path.Combine(plugin.Root, "link", "not", "there", "yet"), build);
    }

    [Fact]
    public async Task An_output_directory_around_a_build_is_refused()
    {
        var build = plugin.BuildOf("linux-x64");
        Directory.CreateDirectory(Path.Combine(plugin.Root, "release"));
        Directory.Move(build, Path.Combine(plugin.Root, "release", "linux-x64"));
        Directory.CreateSymbolicLink(build, Path.Combine("..", "release", "linux-x64"));

        await RefusesToWriteAsync(Path.Combine(plugin.Root, "release"), build);
        await RefusesToWriteAsync(LinkTo("release"), build);
    }

    [Fact]
    public async Task An_output_directory_whose_name_only_starts_like_a_build_is_accepted()
    {
        var result = await plugin.PackWithAsync(
            "--out", plugin.BuildOf("linux-x64") + "-packed", "--build", $"linux-x64={plugin.BuildOf("linux-x64")}", "--unsigned");

        result.ExitCode.Should().Be(0, result.Error);
    }

    [Fact]
    public async Task An_output_link_that_leads_back_to_itself_is_refused()
    {
        var output = Path.Combine(LinkTo("link"), "packed");

        var result = await plugin.PackWithAsync("--out", output, "--build", $"linux-x64={plugin.BuildOf("linux-x64")}", "--unsigned");

        result.ExitCode.Should().Be(1);
        result.Error.Should().Contain("symbolic links");
    }

    [Fact]
    public async Task A_signing_key_inside_a_build_is_refused()
    {
        var (keyPath, _) = await PackHarness.CreateKeyAsync(plugin.BuildOf("linux-x64"), "release");

        await RefusesAsync("The signing key", [.. plugin.BothBuilds, "--key", keyPath, "--signed-by", "acme"]);
    }

    [Fact]
    public async Task Builds_that_together_exceed_the_layer_limit_of_the_host_are_refused()
    {
        foreach (var platform in new[] { "linux-x64", "linux-arm64" })
        {
            await using var file = File.Create(Path.Combine(plugin.BuildOf(platform), "data.bin"));
            file.SetLength(PackCommand.DefaultLayerCapBytes / 2);
        }

        await RefusesAsync("exceeds the");
    }

    [Fact]
    public async Task A_manifest_without_a_declaration_is_refused()
    {
        plugin.Edit(manifest => manifest.Remove("declared"));

        await RefusesAsync("requires a 'declared' section");
    }

    [Fact]
    public async Task A_declaration_that_lacks_a_member_is_refused_with_the_path_of_the_member()
    {
        plugin.Edit(manifest => manifest["declared"]!["parts"]!["blocks"]![0]!.AsObject().Remove("canSuspend"));

        await RefusesAsync("invalid_declaration: The declaration lacks declared.parts.blocks[0].canSuspend.");
    }

    [Fact]
    public async Task A_manifest_the_host_would_refuse_is_refused()
    {
        plugin.Edit(manifest => manifest["deployment"] = new JsonObject());

        await RefusesAsync("cannot deploy workloads");
    }

    [Fact]
    public async Task A_net_manifest_is_not_packed_from_native_builds()
    {
        plugin.Edit(manifest =>
        {
            manifest.Remove("executable");
            manifest["dllAssetName"] = "Acme.dll";
        });

        await RefusesAsync("Pack a .NET plugin with --project");
    }

    [Fact]
    public async Task A_native_manifest_is_not_packed_from_a_project()
    {
        var project = Path.Combine(plugin.Root, "Acme.csproj");
        await File.WriteAllTextAsync(project, "<Project />");

        await RefusesAsync("--build <runtime identifier>=<directory>", "--project", project, "--unsigned");
        await RefusesAsync("pass one of them", ["--project", project, .. plugin.BothBuilds, "--unsigned"]);
    }

    [Theory]
    [InlineData("linux-musl-x64=.")]
    [InlineData("linux-x64")]
    [InlineData("linux-x64=")]
    public Task A_build_option_that_names_no_platform_and_directory_is_refused(string option) =>
        RefusesAsync("is not <runtime identifier>=<directory>", "--build", option, "--unsigned");

    [Fact]
    public async Task A_platform_named_twice_or_without_its_directory_is_refused()
    {
        var build = $"linux-x64={plugin.BuildOf("linux-x64")}";

        await RefusesAsync("names linux-x64 twice", "--build", build, "--build", build, "--unsigned");
        await RefusesAsync("does not exist", "--build", $"linux-x64={plugin.BuildOf("nowhere")}", "--unsigned");
    }
}
