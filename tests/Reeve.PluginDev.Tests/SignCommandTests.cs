using System.Formats.Tar;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Reeve.PluginDev.TestSupport;
using Reeve.PluginPackaging;

namespace Reeve.PluginDev.Tests;

[Collection("Console")]
public sealed class SignCommandTests
{
    private readonly NativePluginSource plugin = new();

    private string ManifestPath => Path.Combine(plugin.Output, "reeve-plugin.json");

    private string LayerPath => Path.Combine(plugin.Output, "layer.tar");

    [Fact]
    public async Task A_signed_output_verifies_and_is_what_a_signed_pack_writes_but_for_the_signatures()
    {
        plugin.Add("linux-x64", "lib/libextra.so", [1, 2, 3]);
        var (keyPath, publicKey) = await PackHarness.CreateKeyAsync(plugin.Root, "release");
        (await plugin.PackAsync("--key", keyPath, "--signed-by", "acme", "--version", "2.1.0")).ExitCode.Should().Be(0);
        var packedAndSigned = WithoutSignatures(await File.ReadAllTextAsync(ManifestPath));
        var entries = EntriesOf(LayerPath);
        (await plugin.PackAsync("--unsigned", "--version", "2.1.0")).ExitCode.Should().Be(0);

        var signed = await SignAsync(keyPath, "acme");

        signed.ExitCode.Should().Be(0, signed.Error);
        var json = await File.ReadAllTextAsync(ManifestPath);
        JsonNode.DeepEquals(WithoutSignatures(json), packedAndSigned).Should().BeTrue();
        EntriesOf(LayerPath).Should().Equal(entries);
        ContentOf(LayerPath, "reeve-plugin.json").Should().Equal(await File.ReadAllBytesAsync(ManifestPath));
        Directory.GetFileSystemEntries(plugin.Output).Select(Path.GetFileName)
            .Should().BeEquivalentTo("linux-x64", "linux-arm64", "reeve-plugin.json", "layer.tar");
        var manifest = PluginManifestReader.Read(json, _ => null);
        manifest.SignedBy.Should().Be("acme");
        foreach (var build in manifest.Builds!)
        {
            var digest = PluginBuildDigest.Compute(plugin.PackedBuildOf(build.Target!), NativePluginSource.Executable).Digest;
            PluginSignatureVerifier.VerifyBuild(publicKey, digest, json, build.Target!, build.Signature!).IsValid.Should().BeTrue();
        }
    }

    [Fact]
    public async Task An_output_that_is_signed_already_is_refused()
    {
        var (keyPath, _) = await PackHarness.CreateKeyAsync(plugin.Root, "release");
        (await plugin.PackAsync()).ExitCode.Should().Be(0);
        (await SignAsync(keyPath, "acme")).ExitCode.Should().Be(0);

        await RefusesAsync("signed already", keyPath);
    }

    [Theory]
    [InlineData("changed")]
    [InlineData("added")]
    [InlineData("removed")]
    [InlineData("manifest")]
    [InlineData("executable")]
    [InlineData("host-written")]
    [InlineData("beside the builds")]
    [InlineData("build removed")]
    public async Task An_output_that_changed_after_pack_is_refused(string change)
    {
        plugin.Add("linux-x64", "lib/libextra.so", [1, 2, 3]);
        (await plugin.PackAsync()).ExitCode.Should().Be(0);
        var build = plugin.PackedBuildOf("linux-x64");
        var reason = change switch
        {
            "changed" => Write(Path.Combine(build, "lib", "libextra.so"), "'linux-x64/lib/libextra.so' is not the file that was packed"),
            "added" => Write(Path.Combine(build, "lib", "libmore.so"), "'linux-x64/lib/libmore.so' is not in layer.tar"),
            "removed" => Delete(Path.Combine(build, "lib", "libextra.so"), "'linux-x64/lib/libextra.so', which is not a file of the output"),
            "manifest" => EditManifest("'reeve-plugin.json' is not the file that was packed"),
            "executable" => Write(Path.Combine(build, NativePluginSource.Executable), "is not the file whose sha256 the manifest names"),
            "host-written" => Write(Path.Combine(build, ".artifact-sha256"), "a file the host writes itself"),
            "beside the builds" => Write(Path.Combine(plugin.Output, "notes.txt"), "'notes.txt'"),
            _ => DeleteBuild(build, "names the build 'linux-x64'"),
        };

        await RefusesAsync(reason, await SomeKeyFileAsync());
    }

    [Fact]
    public async Task A_layer_with_an_entry_that_is_not_a_plain_file_is_refused()
    {
        (await plugin.PackAsync()).ExitCode.Should().Be(0);
        await using (var layer = new FileStream(LayerPath, FileMode.Create))
        await using (var writer = new TarWriter(layer))
            await writer.WriteEntryAsync(new PaxTarEntry(TarEntryType.SymbolicLink, "linux-x64/acme-lamp") { LinkName = "/etc/passwd" });

        await RefusesAsync("layer.tar holds 'linux-x64/acme-lamp'", await SomeKeyFileAsync());
    }

    [Fact]
    public async Task A_link_in_a_build_is_refused()
    {
        (await plugin.PackAsync()).ExitCode.Should().Be(0);
        File.CreateSymbolicLink(Path.Combine(plugin.PackedBuildOf("linux-x64"), "link"), plugin.ManifestPath);

        await RefusesAsync("link", await SomeKeyFileAsync());
    }

    [Theory]
    [InlineData("""{ "ratio": 0.5 }""", "$.ratio")]
    [InlineData("""{ "note": { "a": 1, "a": 2 } }""", "$.note")]
    public async Task A_manifest_only_an_unsigned_pack_accepts_is_refused(string addition, string member)
    {
        var (keyPath, _) = await PackHarness.CreateKeyAsync(plugin.Root, "release");
        var source = await File.ReadAllTextAsync(plugin.ManifestPath);
        await File.WriteAllTextAsync(plugin.ManifestPath, "{" + addition.Trim()[1..^1] + "," + source.Trim()[1..]);
        (await plugin.PackAsync()).ExitCode.Should().Be(0);

        await RefusesAsync(member, keyPath);
    }

    [Fact]
    public async Task A_label_of_the_signer_is_required_unless_the_manifest_has_one()
    {
        (await plugin.PackAsync()).ExitCode.Should().Be(0);

        await RefusesAsync("--signed-by", await SomeKeyFileAsync(), signedBy: null);
    }

    [Fact]
    public async Task A_directory_that_pack_did_not_write_is_refused()
    {
        Directory.CreateDirectory(plugin.Output);

        var result = await SignAsync(await SomeKeyFileAsync(), "acme");

        result.ExitCode.Should().Be(1);
        result.Error.Should().Contain("the output of pack");
    }

    [Fact]
    public async Task A_key_that_is_none_is_refused()
    {
        (await plugin.PackAsync()).ExitCode.Should().Be(0);

        await RefusesAsync("ML-DSA-65", await SomeKeyFileAsync());
    }

    private async Task RefusesAsync(string reason, string keyPath, string? signedBy = "acme")
    {
        var before = Snapshot();

        var result = await SignAsync(keyPath, signedBy);

        result.ExitCode.Should().Be(1);
        result.Error.Should().StartWith("sign: ").And.Contain(reason);
        Snapshot().Should().BeEquivalentTo(before);
    }

    private Dictionary<string, string> Snapshot() =>
        Directory.EnumerateFiles(plugin.Output, "*", SearchOption.AllDirectories)
            .ToDictionary(path => Path.GetRelativePath(plugin.Output, path), path => Convert.ToHexString(File.ReadAllBytes(path)));

    private async Task<string> SomeKeyFileAsync()
    {
        var path = Path.Combine(plugin.Root, "not-a-key.pem");
        await File.WriteAllTextAsync(path, "no key");
        return path;
    }

    private Task<(int ExitCode, string Error)> SignAsync(string keyPath, string? signedBy) =>
        PackHarness.RunSignAsync(["--pack", plugin.Output, "--key", keyPath, .. signedBy is null ? Array.Empty<string>() : ["--signed-by", signedBy]]);

    private static string Write(string path, string reason)
    {
        File.WriteAllText(path, "changed");
        return reason;
    }

    private static string Delete(string path, string reason)
    {
        File.Delete(path);
        return reason;
    }

    private static string DeleteBuild(string directory, string reason)
    {
        Directory.Delete(directory, recursive: true);
        return reason;
    }

    private string EditManifest(string reason)
    {
        var manifest = JsonNode.Parse(File.ReadAllText(ManifestPath))!.AsObject();
        manifest["displayName"] = "Another lamp";
        File.WriteAllText(ManifestPath, manifest.ToJsonString());
        return reason;
    }

    private static JsonObject WithoutSignatures(string json)
    {
        var manifest = JsonNode.Parse(json)!.AsObject();
        foreach (var build in manifest["builds"]!.AsArray())
        {
            build!.AsObject().Remove("signature").Should().BeTrue();
            build.AsObject().Remove("manifestSha256").Should().BeTrue();
        }

        return manifest;
    }

    private static List<(string Name, UnixFileMode Mode, DateTimeOffset Time)> EntriesOf(string layer)
    {
        using var reader = new TarReader(File.OpenRead(layer));
        var entries = new List<(string, UnixFileMode, DateTimeOffset)>();
        while (reader.GetNextEntry() is { } entry) entries.Add((entry.Name, entry.Mode, entry.ModificationTime));
        return entries;
    }

    private static byte[] ContentOf(string layer, string name)
    {
        using var reader = new TarReader(File.OpenRead(layer));
        while (reader.GetNextEntry() is { } entry)
        {
            if (entry.Name != name) continue;
            using var content = new MemoryStream();
            entry.DataStream!.CopyTo(content);
            return content.ToArray();
        }

        throw new InvalidOperationException($"The layer has no {name}.");
    }
}
