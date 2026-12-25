using System.Formats.Tar;
using System.Text.Json;
using AwesomeAssertions;
using Reeve.PluginDev.TestSupport;
using Reeve.PluginPackaging;
using Reeve.Tests.Shared;

namespace Reeve.PluginDev.Tests;

[Collection("Console")]
public sealed class PythonPackTests
{
    private const string TwoVersions = """{ "versions": ["3.14", "3.15"] }""";
    private const string Minimum = """{ "minimum": "3.13" }""";

    private static readonly string[] HostSdk = ["--sdk-version", "1.15.0"];

    private readonly NativePluginSource plugin = new();

    private string PackedManifest => Path.Combine(plugin.Output, "reeve-plugin.json");

    private string[] PackedBuilds =>
        ["--build", $"linux-x64={plugin.PackedBuildOf("linux-x64")}", "--build", $"linux-arm64={plugin.PackedBuildOf("linux-arm64")}"];

    private void AddModule(string platform, string path) => plugin.Add(platform, path, NativePrograms.LibraryForGlibc(platform, "2.17"));

    private async Task RefusesAsync(string code, params string[] reasons)
    {
        var packed = await plugin.PackAsync();
        packed.ExitCode.Should().Be(1);
        packed.Error.Should().ContainAll(reasons);
        Directory.Exists(plugin.Output).Should().BeFalse();

        var validated = await NativePluginSource.ValidateAsync(plugin.ManifestPath, [.. plugin.BothBuilds, .. HostSdk]);
        validated.ExitCode.Should().Be(3);
        var failure = JsonElement.Parse(validated.Output);
        failure.GetProperty("Code").GetString().Should().Be(code);
        failure.GetProperty("Details")[0].GetString().Should().ContainAll(reasons);
    }

    private Task RefusesBuildAsync(params string[] reasons) => RefusesAsync("preflight_native_build_invalid", reasons);

    [Fact]
    public async Task A_signed_package_with_two_platforms_and_two_versions_reads_validates_and_verifies()
    {
        plugin.NeedsPython(TwoVersions);
        foreach (var (platform, machine) in new[] { ("linux-x64", "x86_64"), ("linux-arm64", "aarch64") })
        {
            plugin.Add(platform, "main.py", "import reeve"u8.ToArray());
            plugin.Add(platform, "packages/reeve/__init__.py", []);
            AddModule(platform, "packages/cryptography/_rust.abi3.so");
            foreach (var version in new[] { "314", "315" })
                AddModule(platform, $"packages-cp{version}/orjson/orjson.cpython-{version}-{machine}-linux-gnu.so");
        }
        var (keyPath, publicKey) = await PackHarness.CreateKeyAsync(plugin.Root, "release");

        var packed = await plugin.PackAsync("--key", keyPath, "--signed-by", "acme");

        packed.ExitCode.Should().Be(0, packed.Error);
        var json = await File.ReadAllTextAsync(PackedManifest);
        var manifest = PluginManifestReader.Read(json, _ => null);
        manifest.Python!.Versions.Should().Equal(new Version(3, 14), new Version(3, 15));
        manifest.Builds!.Select(build => build.RuntimeIdentifier).Should().BeEquivalentTo("linux-x64", "linux-arm64");
        foreach (var build in manifest.Builds!)
        {
            var directory = plugin.PackedBuildOf(build.Target!);
            NativePluginFile.ReadFrom(directory).Python.Should().Be(manifest.Python);
            var digest = PluginBuildDigest.Compute(directory, NativePluginSource.Executable).Digest;
            PluginSignatureVerifier.VerifyBuild(publicKey, digest, json, build.Target!, build.Signature!).IsValid.Should().BeTrue();
        }
        (await NativePluginSource.ValidateAsync(PackedManifest, [.. PackedBuilds, .. HostSdk])).ExitCode.Should().Be(0);
        (await LayerAsync()).Should().Contain("linux-arm64/packages-cp315/orjson/orjson.cpython-315-aarch64-linux-gnu.so");
    }

    private async Task<List<string>> LayerAsync()
    {
        await using var layer = File.OpenRead(Path.Combine(plugin.Output, "layer.tar"));
        await using var reader = new TarReader(layer);
        var names = new List<string>();
        while (await reader.GetNextEntryAsync() is { } entry) names.Add(entry.Name);
        return names;
    }

    [Theory]
    [InlineData(TwoVersions)]
    [InlineData(Minimum)]
    public async Task Packages_that_fit_every_version_need_no_directory_per_version(string python)
    {
        plugin.NeedsPython(python);
        plugin.Add("linux-x64", "packages/reeve/__init__.py", []);
        AddModule("linux-x64", "packages/cryptography/_rust.abi3.so");

        var packed = await plugin.PackAsync();

        packed.ExitCode.Should().Be(0, packed.Error);
        var manifest = PluginManifestReader.Read(await File.ReadAllTextAsync(PackedManifest), _ => null);
        NativePluginFile.ReadFrom(plugin.PackedBuildOf("linux-x64")).Python.Should().Be(manifest.Python).And.NotBeNull();
        (await NativePluginSource.ValidateAsync(PackedManifest, [.. PackedBuilds, .. HostSdk])).ExitCode.Should().Be(0);
    }

    [Fact]
    public async Task A_packed_build_for_another_python_than_the_manifest_is_rejected()
    {
        plugin.NeedsPython(Minimum);
        (await plugin.PackAsync()).ExitCode.Should().Be(0);
        var manifest = (await File.ReadAllTextAsync(PackedManifest)).Replace("3.13", "3.14", StringComparison.Ordinal);
        await File.WriteAllTextAsync(PackedManifest, manifest);

        var validated = await NativePluginSource.ValidateAsync(PackedManifest, [.. PackedBuilds, .. HostSdk]);

        validated.ExitCode.Should().Be(3);
        validated.Output.Should().Contain("differs from the manifest at python.");
    }

    [Theory]
    [InlineData("1.14.1")]
    [InlineData("1.0.0")]
    public Task A_floor_below_the_first_sdk_that_knows_python_is_refused(string floor)
    {
        plugin.NeedsPython(Minimum, floor);

        return RefusesAsync("invalid_manifest", floor, "Set minSdkVersion to 1.15.0 or newer");
    }

    [Fact]
    public Task A_malformed_python_member_is_refused()
    {
        plugin.NeedsPython("""{ "minimum": "3" }""");

        return RefusesAsync("invalid_manifest", "'python.minimum'", "3.N");
    }

    [Fact]
    public Task A_directory_for_a_version_that_is_not_listed_is_refused()
    {
        plugin.NeedsPython(TwoVersions);
        foreach (var version in new[] { "313", "314", "315" }) plugin.Add("linux-x64", $"packages-cp{version}/acme.py", []);

        return RefusesBuildAsync("linux-x64", "'packages-cp313'", "lists only 3.14, 3.15", "remove the directory");
    }

    [Fact]
    public Task A_directory_for_one_version_beside_a_minimum_is_refused()
    {
        plugin.NeedsPython(Minimum);
        plugin.Add("linux-x64", "packages-cp314/acme.py", []);

        return RefusesBuildAsync("linux-x64", "'packages-cp314'", "'python.minimum'", "'python.versions'");
    }

    [Fact]
    public Task A_listed_version_without_its_directory_is_refused_when_another_has_one()
    {
        plugin.NeedsPython(TwoVersions);
        plugin.Add("linux-x64", "packages-cp314/acme.py", []);

        return RefusesBuildAsync("linux-x64", "no 'packages-cp315'", "Add the directory");
    }

    [Theory]
    [InlineData("packages/orjson/orjson.cpython-314-x86_64-linux-gnu.so")]
    [InlineData("packages-cp315/orjson/orjson.cpython-314-x86_64-linux-gnu.so")]
    [InlineData("orjson.cpython-314-x86_64-linux-gnu.so")]
    public Task A_module_for_one_version_outside_the_directory_of_that_version_is_refused(string path)
    {
        plugin.NeedsPython(TwoVersions);
        plugin.Add("linux-x64", "packages-cp314/acme.py", []);
        plugin.Add("linux-x64", "packages-cp315/acme.py", []);
        AddModule("linux-x64", path);

        return RefusesBuildAsync("linux-x64", $"'{path}'", "only on Python 3.14", "into 'packages-cp314'");
    }

    [Fact]
    public Task A_module_for_one_version_beside_a_minimum_is_refused()
    {
        plugin.NeedsPython(Minimum);
        AddModule("linux-x64", "packages/orjson/orjson.cpython-314-x86_64-linux-gnu.so");

        return RefusesBuildAsync("only on Python 3.14", "a build of the package that fits every version");
    }

    [Theory]
    [InlineData("packages/cryptography/_rust.abi3.so")]
    [InlineData("packages-cp314/orjson/orjson.cpython-314-x86_64-linux-gnu.so")]
    public Task A_package_for_another_architecture_is_refused(string path)
    {
        plugin.NeedsPython("""{ "versions": ["3.14"] }""");
        plugin.Add("linux-x64", path, NativePrograms.LibraryForGlibc("linux-arm64", "2.17"));

        return RefusesBuildAsync($"'{path}'", "another architecture", "for linux-x64");
    }

    [Fact]
    public Task A_copy_of_the_host_library_in_a_package_is_refused()
    {
        plugin.NeedsPython(Minimum);
        plugin.Add("linux-x64", "packages/reeve/libreeve.so.1", NativePrograms.HostLibrary("linux-x64"));

        return RefusesBuildAsync("contains 'packages/reeve/libreeve.so.1'", "remove the file");
    }
}
