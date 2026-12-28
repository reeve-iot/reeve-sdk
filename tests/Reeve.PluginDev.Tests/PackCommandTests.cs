using System.Formats.Tar;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Reeve.PluginDev;
using Reeve.PluginDev.TestSupport;
using Reeve.PluginPackaging.Hosts;
using Reeve.PluginPackaging.Loading;
using Reeve.PluginPackaging;
using Reeve.PluginPackaging.Declarations;
using Reeve.Tests.Shared;
using static Reeve.PluginDev.TestSupport.PackHarness;

namespace Reeve.PluginDev.Tests;

[Collection("Console")]
public sealed class PackCommandTests : IAsyncLifetime
{
    private static string FixtureFramework => TestBuildOutput.FixtureTargetFramework;
    private static int FixtureMajor => int.Parse(FixtureFramework.AsSpan(3, FixtureFramework.Length - 5));
    private static string NextFramework => $"net{FixtureMajor + 1}.0";
    private readonly string root = Path.Combine(Path.GetTempPath(), "ReevePluginPackTests_" + Guid.NewGuid().ToString("N"));

    public ValueTask InitializeAsync()
    {
        Directory.CreateDirectory(root);
        return ValueTask.CompletedTask;
    }

    public ValueTask DisposeAsync()
    {
        try { Directory.Delete(root, recursive: true); } catch (IOException) { }
        return ValueTask.CompletedTask;
    }

    [Theory]
    [InlineData("{\"compatibility\":{\"maxAppVersion\":\"2.0.0\"}}", "cannot carry a compatibility block")]
    [InlineData("{\"compatibility\":{\"minAppVersion\":\"1.0.0\"}}", "cannot carry a compatibility block")]
    public async Task A_list_pack_refuses_manifests_whose_runtime_or_ceiling_would_be_lost(string extra, string reason)
    {
        var mock = new MockPack(root, FixtureFramework);
        var manifest = Path.Combine(root, "constraint-reeve-plugin.json");
        await File.WriteAllTextAsync(manifest, $$"""
            { "pluginTypeId": "fixture", "displayName": "Fixture", "version": "1.0.0", "dllAssetName": "Fixture.dll", "minSdkVersion": "1.0.0", {{extra[1..^1]}} }
            """);

        var result = await RunPackAsync(mock.Project, manifest, Path.Combine(root, "constraint-out"), runner: mock.Runner);

        result.ExitCode.Should().Be(1);
        result.Error.Should().Contain(reason);
        mock.Calls.Should().BeEmpty();
        Directory.Exists(Path.Combine(root, "constraint-out")).Should().BeFalse();
    }

    [Theory]
    [InlineData("\"not-a-deployment\"")]
    [InlineData("{ \"workloads\": \"nonsense\" }")]
    public async Task A_pack_refuses_a_deployment_section_the_install_refuses_with_the_installs_reason(string deployment)
    {
        var mock = new MockPack(root, FixtureFramework);
        var manifest = mock.Manifest;
        var document = JsonNode.Parse(await File.ReadAllTextAsync(manifest))!.AsObject();
        document["deployment"] = JsonNode.Parse(deployment);
        await File.WriteAllTextAsync(manifest, document.ToJsonString());

        var result = await RunPackAsync(mock.Project, manifest, Path.Combine(root, "deployment-out"), runner: mock.Runner);

        result.ExitCode.Should().Be(1);
        result.Error.Should().Contain("invalid_manifest");
        Directory.Exists(Path.Combine(root, "deployment-out")).Should().BeFalse();
    }

    [Fact]
    public async Task A_framework_build_that_holds_the_file_of_a_native_plugin_is_refused()
    {
        var mock = new MockPack(root, FixtureFramework) { ExtraFiles = new Dictionary<string, byte[]> { [NativePluginFile.FileName] = "{}"u8.ToArray() } };

        var result = await RunPackAsync(mock.Project, mock.Manifest, Path.Combine(root, "native-marker"), runner: mock.Runner);

        result.ExitCode.Should().Be(1);
        result.Error.Should().Contain("the file that marks a native plugin");
    }

    [Fact]
    public async Task A_signed_dual_framework_pack_stamps_each_build_and_emits_one_reproducible_layer()
    {
        var frameworks = $"{FixtureFramework};{NextFramework}";
        var mock = new MockPack(root, frameworks) { IncludeIndependentlyVersioned = true, SdkVersion = "1.0.2" };
        var (keyPath, _) = await CreateKeyAsync("signing");
        var output = Path.Combine(root, "packed");

        var result = await RunPackAsync(mock.Project, mock.Manifest, output, mock.Runner, ["--key", keyPath, "--signed-by", "reeve", "--version", "2.0.0"]);

        result.ExitCode.Should().Be(0, result.Error);
        var manifest = JsonElement.Parse(await File.ReadAllTextAsync(Path.Combine(output, "reeve-plugin.json")));
        var builds = manifest.GetProperty("builds").EnumerateArray().ToArray();
        manifest.GetProperty("version").GetString().Should().Be("2.0.0");
        foreach (var topLevel in new[] { "sha256", "signature", "minSdkVersion", "compatibility" })
            manifest.TryGetProperty(topLevel, out _).Should().BeFalse($"a list manifest keeps {topLevel} per build");
        builds.Select(build => build.GetProperty("targetFramework").GetString())
            .Should().BeEquivalentTo(new[] { FixtureFramework, NextFramework });
        foreach (var build in builds)
        {
            var framework = build.GetProperty("targetFramework").GetString()!;
            var dllPath = Path.Combine(output, framework, "FixturePlugin.dll");
            File.Exists(dllPath).Should().BeTrue();
            File.Exists(Path.Combine(output, framework, "reeve-plugin.json")).Should().BeFalse();
            File.Exists(Path.Combine(output, framework, "Reeve.PluginAbstractions.dll")).Should().BeFalse();
            File.Exists(Path.Combine(output, framework, "Sodium.Only.dll")).Should().BeFalse("it is reachable only through a host-shared package");
            File.Exists(Path.Combine(output, framework, "Direct.Package.dll")).Should().BeTrue("the plugin references it directly");
            File.Exists(Path.Combine(output, framework, "ReeveWorkflow.Abstractions.dll")).Should().BeFalse();
            var hash = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(dllPath))).ToLowerInvariant();
            build.GetProperty("sha256").GetString().Should().Be(hash);
            build.GetProperty("minSdkVersion").GetString().Should().Be("1.0.2");
        }

        var entries = ReadTar(Path.Combine(output, "layer.tar"));
        entries.Select(entry => entry.Name).Should().Contain("reeve-plugin.json")
            .And.Contain($"{FixtureFramework}/FixturePlugin.dll").And.Contain($"{NextFramework}/FixturePlugin.dll")
            .And.BeInAscendingOrder(StringComparer.Ordinal);
        entries.Select(entry => entry.Name).Should().NotContain(name => name.EndsWith("/reeve-plugin.json", StringComparison.Ordinal));
        entries.Select(entry => entry.Name).Should().NotContain(name => name.EndsWith(".pdb", StringComparison.OrdinalIgnoreCase),
            "the host does not extract debug symbols, so a release carries none");
        Directory.EnumerateFiles(output, "*", SearchOption.AllDirectories)
            .Should().NotContain(path => path.EndsWith(".pdb", StringComparison.OrdinalIgnoreCase));
        entries.Should().NotBeEmpty().And.OnlyContain(entry => entry.ModificationTime == DateTimeOffset.UnixEpoch && entry.Uid == 0 && entry.Gid == 0
            && entry.Mode == (UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead));
    }

    [Fact]
    public async Task A_signature_pack_writes_verifies_with_the_sdk_verifier_and_only_under_the_signing_key()
    {
        var frameworks = $"{FixtureFramework};{NextFramework}";
        var mock = new MockPack(root, frameworks);
        var (keyPath, publicKey) = await CreateKeyAsync("verifiable");
        var (_, otherPublicKey) = await CreateKeyAsync("other");
        var output = Path.Combine(root, "verifiable-out");

        var result = await RunPackAsync(mock.Project, mock.Manifest, output, mock.Runner, ["--key", keyPath, "--signed-by", "reeve"]);

        result.ExitCode.Should().Be(0, result.Error);
        var manifestText = await File.ReadAllTextAsync(Path.Combine(output, "reeve-plugin.json"));
        var builds = JsonElement.Parse(manifestText).GetProperty("builds").EnumerateArray().ToArray();
        builds.Should().HaveCount(2);
        foreach (var build in builds)
        {
            var framework = build.GetProperty("targetFramework").GetString()!;
            build.GetProperty("manifestSha256").GetString().Should().Be(PluginManifestDigest.Compute(manifestText, framework));
            var signature = build.GetProperty("signature").GetString()!;
            var digest = PluginBuildDigest.Compute(Path.Combine(output, build.GetProperty("targetFramework").GetString()!), "FixturePlugin.dll").Digest;
            signature.Should().HaveLength(PluginSignatureVerifier.SignatureBase64Length);
            PluginManifestSignatureRules.ValidateSignatureFields(signature, "reeve").Should().BeEmpty();
            PluginSignatureVerifier.VerifyBuild(publicKey, digest, manifestText, framework, signature).IsValid.Should().BeTrue();
            PluginSignatureVerifier.VerifyBuild(otherPublicKey, digest, manifestText, framework, signature).Status.Should().Be(PluginSignatureStatus.Mismatch);
            PluginSignatureVerifier.VerifyBuild(publicKey, digest[..^1] + (digest[^1] == '0' ? "1" : "0"), manifestText, framework, signature).Status.Should().Be(PluginSignatureStatus.Mismatch);
            foreach (var tamper in new Action<JsonObject>[]
            {
                root => root["version"] = "9.9.9",
                root => root["builds"]!.AsArray().Single(entry => entry!["targetFramework"]!.GetValue<string>() == framework)!["minSdkVersion"] = "1.9.9",
                root => root["builds"]!.AsArray().Single(entry => entry!["targetFramework"]!.GetValue<string>() == framework)!["sha256"] = new string('0', 64),
            })
            {
                var changed = JsonNode.Parse(manifestText)!.AsObject();
                tamper(changed);
                PluginSignatureVerifier.VerifyBuild(publicKey, digest, changed.ToJsonString(), framework, signature).Status.Should().Be(PluginSignatureStatus.ManifestMismatch);
            }
        }
    }

    [Fact]
    public async Task Signing_an_unsigned_pack_runs_nothing_of_the_plugin_and_verifies()
    {
        var trace = Path.Combine(root, "loaded.txt");
        var mock = new MockPack(root, FixtureFramework)
        {
            EntryAssembly = DeclaredPlugin("fixture", "Traced",
                members: $"static DeclaredFactory() => System.IO.File.AppendAllText({JsonSerializer.Serialize(trace)}, \"loaded\");"),
        };
        var (keyPath, publicKey) = await CreateKeyAsync("two-steps");
        var output = Path.Combine(root, "two-steps-out");
        var packed = await RunPackAsync(mock.Project, mock.Manifest, output, mock.Runner);
        packed.ExitCode.Should().Be(0, packed.Error);
        File.Exists(trace).Should().BeTrue("pack loads the build to describe it");
        File.Delete(trace);
        var calls = mock.Calls.Count;

        var signed = await RunSignAsync(["--pack", output, "--key", keyPath, "--signed-by", "reeve"]);

        signed.ExitCode.Should().Be(0, signed.Error);
        File.Exists(trace).Should().BeFalse();
        mock.Calls.Should().HaveCount(calls);
        var manifestText = await File.ReadAllTextAsync(Path.Combine(output, "reeve-plugin.json"));
        var build = JsonElement.Parse(manifestText).GetProperty("builds")[0];
        var digest = PluginBuildDigest.Compute(Path.Combine(output, FixtureFramework), "FixturePlugin.dll").Digest;
        PluginSignatureVerifier.VerifyBuild(publicKey, digest, manifestText, FixtureFramework, build.GetProperty("signature").GetString()!).IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task An_Ed25519_key_is_refused_with_the_command_that_makes_the_right_key_and_nothing_is_published()
    {
        var mock = new MockPack(root, FixtureFramework);
        var keyPath = Path.Combine(root, "ed25519.pem");
        await File.WriteAllTextAsync(keyPath, """
            -----BEGIN PRIVATE KEY-----
            MC4CAQAwBQYDK2VwBCIEII4ohnkvkxWBJldjtzl68W+8/NdMqSmizUk71+LODPJy
            -----END PRIVATE KEY-----
            """);
        var output = Path.Combine(root, "ed25519-out");

        var result = await RunPackAsync(mock.Project, mock.Manifest, output, mock.Runner, ["--key", keyPath, "--signed-by", "reeve"]);

        result.ExitCode.Should().Be(1);
        result.Error.Should().Contain("ML-DSA-65").And.Contain("openssl genpkey -algorithm ML-DSA-65");
        mock.Publishes.Should().BeEmpty();
        Directory.Exists(output).Should().BeFalse();
    }

    [Fact]
    public async Task A_key_file_that_is_not_a_key_is_refused_with_the_command_that_makes_the_right_key()
    {
        var mock = new MockPack(root, FixtureFramework);
        var keyPath = Path.Combine(root, "garbage.pem");
        await File.WriteAllTextAsync(keyPath, "this is not a key");
        var output = Path.Combine(root, "garbage-out");

        var result = await RunPackAsync(mock.Project, mock.Manifest, output, mock.Runner, ["--key", keyPath, "--signed-by", "reeve"]);

        result.ExitCode.Should().Be(1);
        result.Error.Should().Contain("openssl genpkey -algorithm ML-DSA-65");
        mock.Publishes.Should().BeEmpty();
        Directory.Exists(output).Should().BeFalse();
    }

    [Fact]
    public async Task A_key_made_by_OpenSSL_signs_and_the_signature_verifies_with_the_published_public_key()
    {
        var mock = new MockPack(root, FixtureFramework);
        var keyPath = Path.Combine(root, "openssl.pem");
        await File.WriteAllTextAsync(keyPath, MlDsaVector.PrivateKeyPem);
        var output = Path.Combine(root, "openssl-out");

        var result = await RunPackAsync(mock.Project, mock.Manifest, output, mock.Runner, ["--key", keyPath, "--signed-by", "reeve"]);

        result.ExitCode.Should().Be(0, result.Error);
        var manifestText = await File.ReadAllTextAsync(Path.Combine(output, "reeve-plugin.json"));
        var build = JsonElement.Parse(manifestText).GetProperty("builds")[0];
        var digest = PluginBuildDigest.Compute(Path.Combine(output, FixtureFramework), "FixturePlugin.dll").Digest;
        PluginSignatureVerifier.VerifyBuild(MlDsaVector.PublicKeyBase64, digest, manifestText, FixtureFramework, build.GetProperty("signature").GetString()!).IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task An_encrypted_key_is_refused_with_a_message_that_says_how_to_decrypt_it()
    {
        var mock = new MockPack(root, FixtureFramework);
        using var key = MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa65);
        var keyPath = Path.Combine(root, "encrypted.pem");
        await File.WriteAllTextAsync(keyPath, key.ExportEncryptedPkcs8PrivateKeyPem("secret", new PbeParameters(PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, 1000)));

        var result = await RunPackAsync(mock.Project, mock.Manifest, Path.Combine(root, "encrypted-out"), mock.Runner, ["--key", keyPath, "--signed-by", "reeve"]);

        result.ExitCode.Should().Be(1);
        result.Error.Should().Contain("encrypted").And.Contain("openssl pkey -in").And.NotContain("secret");
        mock.Publishes.Should().BeEmpty();
    }

    [Fact]
    public async Task A_key_of_another_ML_DSA_parameter_set_is_refused()
    {
        var mock = new MockPack(root, FixtureFramework);
        using var key = MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa44);
        var keyPath = Path.Combine(root, "mldsa44.pem");
        await File.WriteAllTextAsync(keyPath, key.ExportPkcs8PrivateKeyPem());

        var result = await RunPackAsync(mock.Project, mock.Manifest, Path.Combine(root, "mldsa44-out"), mock.Runner, ["--key", keyPath, "--signed-by", "reeve"]);

        result.ExitCode.Should().Be(1);
        result.Error.Should().Contain("ML-DSA-65").And.Contain("openssl genpkey -algorithm ML-DSA-65");
        mock.Publishes.Should().BeEmpty();
    }

    [Fact]
    public async Task A_public_key_pem_is_refused_as_a_signing_key()
    {
        var mock = new MockPack(root, FixtureFramework);
        using var key = MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa65);
        var keyPath = Path.Combine(root, "public.pem");
        await File.WriteAllTextAsync(keyPath, key.ExportSubjectPublicKeyInfoPem());

        var result = await RunPackAsync(mock.Project, mock.Manifest, Path.Combine(root, "public-out"), mock.Runner, ["--key", keyPath, "--signed-by", "reeve"]);

        result.ExitCode.Should().Be(1);
        result.Error.Should().Contain("openssl genpkey -algorithm ML-DSA-65");
        mock.Publishes.Should().BeEmpty();
    }

    [Fact]
    public async Task A_project_without_the_plugin_sdk_is_refused_and_leaves_no_output()
    {
        var mock = new MockPack(root, FixtureFramework) { WithoutSdk = true };

        var result = await RunPackAsync(mock.Project, mock.Manifest, Path.Combine(root, "nosdk"), runner: mock.Runner);

        result.ExitCode.Should().Be(1);
        result.Error.Should().Contain("no Reeve.PluginAbstractions reference").And.Contain("workflow-block-only");
        Directory.Exists(Path.Combine(root, "nosdk")).Should().BeFalse();
    }

    [Fact]
    public async Task The_same_inputs_pack_to_the_same_layer_bytes()
    {
        var mock = new MockPack(root, FixtureFramework) { PublishedAt = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc) };
        (await RunPackAsync(mock.Project, mock.Manifest, Path.Combine(root, "first"), runner: mock.Runner)).ExitCode.Should().Be(0);
        mock.PublishedAt = new DateTime(2025, 6, 1, 12, 30, 0, DateTimeKind.Utc);
        (await RunPackAsync(mock.Project, mock.Manifest, Path.Combine(root, "second"), runner: mock.Runner)).ExitCode.Should().Be(0);

        (await File.ReadAllBytesAsync(Path.Combine(root, "second", "layer.tar")))
            .Should().Equal(await File.ReadAllBytesAsync(Path.Combine(root, "first", "layer.tar")));
    }

    [Fact]
    public async Task A_build_floor_is_never_below_the_committed_floor()
    {
        var mock = new MockPack(root, FixtureFramework) { CommittedFloor = "1.1.0" };

        var result = await RunPackAsync(mock.Project, mock.Manifest, Path.Combine(root, "floor"), runner: mock.Runner);

        result.ExitCode.Should().Be(0, result.Error);
        var build = JsonElement.Parse(await File.ReadAllTextAsync(Path.Combine(root, "floor", "reeve-plugin.json"))).GetProperty("builds")[0];
        build.GetProperty("minSdkVersion").GetString().Should().Be("1.1.0");
    }

    [Fact]
    public async Task A_committed_minBackendVersion_is_refused_with_a_message_that_names_the_rename()
    {
        var mock = new MockPack(root, FixtureFramework);
        var manifest = Path.Combine(root, "pre-split-reeve-plugin.json");
        await File.WriteAllTextAsync(manifest, """
            { "pluginTypeId": "fixture", "displayName": "Fixture", "version": "1.0.0", "dllAssetName": "FixturePlugin.dll", "minBackendVersion": "2.17.0" }
            """);

        var result = await RunPackAsync(mock.Project, manifest, Path.Combine(root, "pre-split-out"), runner: mock.Runner);

        result.ExitCode.Should().Be(1);
        result.Error.Should().Contain("minBackendVersion").And.Contain("minSdkVersion").And.Contain("renamed");
        mock.Calls.Should().BeEmpty();
        Directory.Exists(Path.Combine(root, "pre-split-out")).Should().BeFalse();
    }

    [Fact]
    public async Task A_committed_minBackendVersion_is_refused_even_beside_minSdkVersion()
    {
        var mock = new MockPack(root, FixtureFramework);
        var manifest = Path.Combine(root, "both-reeve-plugin.json");
        await File.WriteAllTextAsync(manifest, """
            { "pluginTypeId": "fixture", "displayName": "Fixture", "version": "1.0.0", "dllAssetName": "FixturePlugin.dll", "minSdkVersion": "1.4.0", "minBackendVersion": "2.17.0" }
            """);

        var result = await RunPackAsync(mock.Project, manifest, Path.Combine(root, "both-out"), runner: mock.Runner);

        result.ExitCode.Should().Be(1);
        result.Error.Should().Contain("minBackendVersion").And.Contain("renamed");
        mock.Calls.Should().BeEmpty();
    }

    [Theory]
    [InlineData("", "requires a committed 'minSdkVersion'")]
    [InlineData(", \"minSdkVersion\": \"soon\"", "is not a version")]
    [InlineData(", \"minSdkVersion\": 5", "requires a committed 'minSdkVersion'")]
    public async Task A_manifest_without_a_usable_committed_floor_is_refused_before_anything_is_built(string floor, string reason)
    {
        var mock = new MockPack(root, FixtureFramework);
        var manifest = Path.Combine(root, "no-floor-reeve-plugin.json");
        await File.WriteAllTextAsync(manifest, $$"""
            { "pluginTypeId": "fixture", "displayName": "Fixture", "version": "1.0.0", "dllAssetName": "FixturePlugin.dll"{{floor}} }
            """);

        var result = await RunPackAsync(mock.Project, manifest, Path.Combine(root, "no-floor-out"), runner: mock.Runner);

        result.ExitCode.Should().Be(1);
        result.Error.Should().Contain(reason);
        mock.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task A_committed_floor_in_another_major_than_the_sdk_the_plugin_builds_against_is_refused()
    {
        var mock = new MockPack(root, FixtureFramework) { CommittedFloor = "2.0.0" };

        var result = await RunPackAsync(mock.Project, mock.Manifest, Path.Combine(root, "major-out"), runner: mock.Runner);

        result.ExitCode.Should().Be(1);
        result.Error.Should().Contain("2.0.0").And.Contain("1.0.0").And.Contain("same major");
        Directory.Exists(Path.Combine(root, "major-out")).Should().BeFalse();
    }

    [Fact]
    public async Task A_compatibility_block_is_refused_with_a_message_that_points_to_minSdkVersion()
    {
        var mock = new MockPack(root, FixtureFramework);
        var manifest = Path.Combine(root, "compat-reeve-plugin.json");
        await File.WriteAllTextAsync(manifest, """
            { "pluginTypeId": "fixture", "displayName": "Fixture", "version": "1.0.0", "dllAssetName": "FixturePlugin.dll", "minSdkVersion": "1.0.0", "compatibility": {"maxAppVersion": "2.0.0"} }
            """);

        var result = await RunPackAsync(mock.Project, manifest, Path.Combine(root, "compat-out"), runner: mock.Runner);

        result.ExitCode.Should().Be(1);
        result.Error.Should().Contain("compatibility block").And.Contain("minSdkVersion");
    }

    [Fact]
    public async Task A_build_never_carries_the_pre_split_floor_name()
    {
        var mock = new MockPack(root, FixtureFramework);

        var result = await RunPackAsync(mock.Project, mock.Manifest, Path.Combine(root, "renamed"), runner: mock.Runner);

        result.ExitCode.Should().Be(0, result.Error);
        var build = JsonElement.Parse(await File.ReadAllTextAsync(Path.Combine(root, "renamed", "reeve-plugin.json"))).GetProperty("builds")[0];
        build.TryGetProperty("minBackendVersion", out _).Should().BeFalse();
        build.GetProperty("minSdkVersion").GetString().Should().Be("1.0.0");
    }

    [Fact]
    public async Task An_assembly_versioned_apart_from_the_framework_is_not_held_to_it()
    {
        var mock = new MockPack(root, FixtureFramework) { IncludeIndependentlyVersioned = true };

        var result = await RunPackAsync(mock.Project, mock.Manifest, Path.Combine(root, "independent"), runner: mock.Runner);

        result.ExitCode.Should().Be(0, result.Error);
    }

    [Theory]
    [InlineData("cast/v1.2.3", "1.2.3")]
    [InlineData("v2.0.1", "2.0.1")]
    [InlineData("3.4.5-rc.1", "3.4.5-rc.1")]
    public async Task A_release_tag_is_normalised_to_the_version_it_stamps(string tag, string expected)
    {
        var mock = new MockPack(root, FixtureFramework);
        var output = Path.Combine(root, "tagged");

        var result = await WithTagAsync(tag, () => RunPackAsync(mock.Project, mock.Manifest, output, runner: mock.Runner));

        result.ExitCode.Should().Be(0, result.Error);
        JsonElement.Parse(await File.ReadAllTextAsync(Path.Combine(output, "reeve-plugin.json"))).GetProperty("version").GetString().Should().Be(expected);
        mock.Publishes.Should().NotBeEmpty().And.OnlyContain(call => call.Contains("-p:Version=" + expected) && call.Contains("-p:InformationalVersion=" + expected));
    }

    [Theory]
    [InlineData("main")]
    [InlineData("42/merge")]
    public async Task A_branch_ref_name_is_not_read_as_the_version(string branch)
    {
        var mock = new MockPack(root, FixtureFramework);
        var output = Path.Combine(root, "branch");

        var result = await WithRefAsync(branch, "branch", () => RunPackAsync(mock.Project, mock.Manifest, output, runner: mock.Runner));

        result.ExitCode.Should().Be(0, result.Error);
        JsonElement.Parse(await File.ReadAllTextAsync(Path.Combine(output, "reeve-plugin.json"))).GetProperty("version").GetString().Should().Be(mock.ManifestVersion);
    }

    [Theory]
    [InlineData("REPLACED_BY_CI", null)]
    [InlineData("1.2.3", "cast/not-a-version")]
    [InlineData("1.2.3", "v1.2")]
    public async Task A_version_that_is_not_semver_is_refused_before_anything_is_published(string manifestVersion, string? tag)
    {
        var mock = new MockPack(root, FixtureFramework) { ManifestVersion = manifestVersion };

        var result = await WithTagAsync(tag, () => RunPackAsync(mock.Project, mock.Manifest, Path.Combine(root, "refused"), runner: mock.Runner));

        result.ExitCode.Should().Be(1);
        result.Error.Should().Contain("SemVer");
        mock.Calls.Should().BeEmpty();
        Directory.Exists(Path.Combine(root, "refused")).Should().BeFalse();
    }

    [Fact]
    public async Task A_layer_over_the_extraction_cap_is_refused_and_leaves_the_output_alone()
    {
        var output = Path.Combine(root, "capped");
        var good = new MockPack(root, FixtureFramework);
        (await RunPackAsync(good.Project, good.Manifest, output, runner: good.Runner)).ExitCode.Should().Be(0);
        var before = await File.ReadAllBytesAsync(Path.Combine(output, "layer.tar"));
        var big = new MockPack(root, FixtureFramework) { PaddingBytes = PackCommand.DefaultLayerCapBytes };

        var result = await RunPackAsync(big.Project, big.Manifest, output, runner: big.Runner);

        result.ExitCode.Should().Be(1);
        result.Error.Should().Contain("extraction cap");
        (await File.ReadAllBytesAsync(Path.Combine(output, "layer.tar"))).Should().Equal(before);
        Directory.GetFileSystemEntries(output).Select(Path.GetFileName).Should().BeEquivalentTo("layer.tar", "reeve-plugin.json", FixtureFramework);
    }

    [Fact]
    public async Task Staging_lives_inside_the_output_so_the_final_move_never_leaves_its_filesystem()
    {
        var mock = new MockPack(root, FixtureFramework);
        var output = Path.Combine(root, "beside");

        (await RunPackAsync(mock.Project, mock.Manifest, output, runner: mock.Runner)).ExitCode.Should().Be(0);

        mock.PublishDirectories.Should().NotBeEmpty().And.OnlyContain(dir => dir.StartsWith(output + Path.DirectorySeparatorChar, StringComparison.Ordinal));
        Directory.GetFileSystemEntries(output).Select(Path.GetFileName).Should().BeEquivalentTo("layer.tar", "reeve-plugin.json", FixtureFramework);
    }

    [Fact]
    public async Task A_non_empty_output_that_is_not_a_previous_pack_is_refused_and_untouched()
    {
        var mock = new MockPack(root, FixtureFramework);
        var output = Path.Combine(root, "shared-folder");
        Directory.CreateDirectory(Path.Combine(output, "src"));
        await File.WriteAllTextAsync(Path.Combine(output, "src", "keep.cs"), "keep");
        await File.WriteAllTextAsync(Path.Combine(output, "reeve-plugin.json"), "{}");

        var result = await RunPackAsync(mock.Project, mock.Manifest, output, runner: mock.Runner);

        result.ExitCode.Should().Be(1);
        result.Error.Should().Contain("not empty");
        File.ReadAllText(Path.Combine(output, "src", "keep.cs")).Should().Be("keep");
        mock.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task A_previous_pack_output_is_replaced_without_leaving_its_stale_builds()
    {
        var output = Path.Combine(root, "again");
        var dual = new MockPack(root, $"{FixtureFramework};{NextFramework}");
        (await RunPackAsync(dual.Project, dual.Manifest, output, runner: dual.Runner)).ExitCode.Should().Be(0);
        var single = new MockPack(root, FixtureFramework);

        (await RunPackAsync(single.Project, single.Manifest, output, runner: single.Runner)).ExitCode.Should().Be(0);

        Directory.GetFileSystemEntries(output).Select(Path.GetFileName).Should().BeEquivalentTo("layer.tar", "reeve-plugin.json", FixtureFramework);
    }

    [Fact]
    public async Task A_failed_pack_leaves_the_previous_output_whole()
    {
        var output = Path.Combine(root, "stable");
        var good = new MockPack(root, FixtureFramework);
        (await RunPackAsync(good.Project, good.Manifest, output, runner: good.Runner)).ExitCode.Should().Be(0);
        var manifestBefore = await File.ReadAllTextAsync(Path.Combine(output, "reeve-plugin.json"));
        var failing = new MockPack(root, FixtureFramework) { FailPublish = true };

        var result = await RunPackAsync(failing.Project, failing.Manifest, output, failing.Runner, ["--version", "9.9.9"]);

        result.ExitCode.Should().Be(1);
        (await File.ReadAllTextAsync(Path.Combine(output, "reeve-plugin.json"))).Should().Be(manifestBefore);
        Directory.GetFileSystemEntries(output).Select(Path.GetFileName).Should().BeEquivalentTo("layer.tar", "reeve-plugin.json", FixtureFramework);
    }

    [Fact]
    public async Task An_explicit_signed_by_replaces_the_committed_label()
    {
        var mock = new MockPack(root, FixtureFramework);
        var output = Path.Combine(root, "label-override");
        var committed = Path.Combine(root, "label-override.json");
        await File.WriteAllTextAsync(committed, """
            { "pluginTypeId": "fixture", "displayName": "Fixture", "version": "1.0.0", "dllAssetName": "FixturePlugin.dll", "minSdkVersion": "1.0.0", "signedBy": "old" }
            """);
        var (keyPath, _) = await CreateKeyAsync("label-override");

        (await RunPackAsync(mock.Project, committed, output, mock.Runner, ["--key", keyPath, "--signed-by", "  acme  "])).ExitCode.Should().Be(0);

        PluginManifestReader.Read(await File.ReadAllTextAsync(Path.Combine(output, "reeve-plugin.json")), _ => null).SignedBy.Should().Be("acme");
    }

    [Fact]
    public async Task A_label_that_looks_like_the_help_word_is_a_label_not_a_request_for_help()
    {
        var mock = new MockPack(root, FixtureFramework);
        var output = Path.Combine(root, "label-help");
        var (keyPath, _) = await CreateKeyAsync("label-help");

        (await RunPackAsync(mock.Project, mock.Manifest, output, mock.Runner, ["--key", keyPath, "--signed-by", "help"])).ExitCode.Should().Be(0);

        PluginManifestReader.Read(await File.ReadAllTextAsync(Path.Combine(output, "reeve-plugin.json")), _ => null).SignedBy.Should().Be("help");
    }

    [Theory]
    [InlineData("--signed-by")]
    [InlineData("--signed-by=")]
    [InlineData("--signed-by=bad\u0007label")]
    public async Task A_signed_by_label_the_host_would_not_accept_is_refused_before_publish(string argument)
    {
        var mock = new MockPack(root, FixtureFramework);
        var output = Path.Combine(root, "label-refused");

        var result = await RunPackAsync(mock.Project, mock.Manifest, output, mock.Runner, [argument]);

        result.ExitCode.Should().Be(1);
        result.Error.Should().Contain("--signed-by");
        mock.Publishes.Should().BeEmpty();
        Directory.Exists(output).Should().BeFalse();
    }

    [Fact]
    public async Task A_pack_with_no_key_and_no_unsigned_flag_is_refused_before_publish()
    {
        var mock = new MockPack(root, FixtureFramework);
        var output = Path.Combine(root, "no-key");

        var result = await RunPackAsync(mock.Project, mock.Manifest, output, mock.Runner, [], addUnsigned: false);

        result.ExitCode.Should().Be(1);
        result.Error.Should().Contain("--unsigned");
        mock.Calls.Should().BeEmpty();
        Directory.Exists(output).Should().BeFalse();
    }

    [Fact]
    public async Task An_unsigned_pack_says_so_and_writes_builds_without_a_signature()
    {
        var mock = new MockPack(root, FixtureFramework);
        var output = Path.Combine(root, "unsigned");

        var result = await RunPackAsync(mock.Project, mock.Manifest, output, mock.Runner, ["--unsigned"], addUnsigned: false);

        result.ExitCode.Should().Be(0, result.Error);
        result.Error.Should().Contain("UNSIGNED");
        var manifest = PluginManifestReader.Read(await File.ReadAllTextAsync(Path.Combine(output, "reeve-plugin.json")), _ => null);
        manifest.Builds.Should().NotBeEmpty().And.OnlyContain(build => string.IsNullOrEmpty(build.Signature));
    }

    [Theory]
    [InlineData("--unsigned=false")]
    [InlineData("--unsigned=0")]
    public async Task Unsigned_takes_no_value_so_a_typo_of_the_opt_in_is_not_an_opt_in(string argument)
    {
        var mock = new MockPack(root, FixtureFramework);
        var output = Path.Combine(root, "unsigned-value");

        var result = await RunPackAsync(mock.Project, mock.Manifest, output, mock.Runner, [argument], addUnsigned: false);

        result.ExitCode.Should().Be(1);
        mock.Calls.Should().BeEmpty();
        Directory.Exists(output).Should().BeFalse();
    }

    [Fact]
    public async Task A_key_without_any_signer_label_is_refused_before_publish()
    {
        var mock = new MockPack(root, FixtureFramework);
        var output = Path.Combine(root, "key-no-label");
        var (keyPath, _) = await CreateKeyAsync("key-no-label");

        var result = await RunPackAsync(mock.Project, mock.Manifest, output, mock.Runner, ["--key", keyPath]);

        result.ExitCode.Should().Be(1);
        result.Error.Should().Contain("--signed-by");
        mock.Calls.Should().BeEmpty();
        Directory.Exists(output).Should().BeFalse();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Unsigned_contradicts_a_key_and_a_label_and_is_refused_before_publish(bool withKey)
    {
        var mock = new MockPack(root, FixtureFramework);
        var output = Path.Combine(root, "unsigned-contradiction");
        string[] extra = withKey ? ["--unsigned", "--key", (await CreateKeyAsync("contradiction")).KeyPath] : ["--unsigned", "--signed-by", "reeve"];

        var result = await RunPackAsync(mock.Project, mock.Manifest, output, mock.Runner, extra, addUnsigned: false);

        result.ExitCode.Should().Be(1);
        mock.Calls.Should().BeEmpty();
        Directory.Exists(output).Should().BeFalse();
    }

    [Fact]
    public async Task A_manifest_the_backend_would_refuse_is_refused_and_leaves_no_output()
    {
        var mock = new MockPack(root, FixtureFramework);
        var manifest = Path.Combine(root, "refused-reeve-plugin.json");
        await File.WriteAllTextAsync(manifest, """
            { "pluginTypeId": "fixture", "displayName": "Fixture", "version": "1.0.0", "dllAssetName": "FixturePlugin.dll", "minSdkVersion": "1.0.0", "SHA256": "00" }
            """);
        var output = Path.Combine(root, "refused-out");

        var result = await RunPackAsync(mock.Project, manifest, output, runner: mock.Runner);

        result.ExitCode.Should().Be(1);
        result.Error.Should().Contain("would refuse the written manifest (invalid_build)");
        Directory.Exists(output).Should().BeFalse();
    }

    [Fact]
    public async Task A_signed_pack_refuses_a_manifest_number_that_is_not_an_integer_and_names_it()
    {
        var mock = new MockPack(root, FixtureFramework);
        var (keyPath, _) = await CreateKeyAsync("float");
        var manifest = Path.Combine(root, "float-reeve-plugin.json");
        await File.WriteAllTextAsync(manifest, """
            { "pluginTypeId": "fixture", "displayName": "Fixture", "version": "1.0.0", "dllAssetName": "FixturePlugin.dll", "minSdkVersion": "1.0.0", "ratio": 0.5 }
            """);
        var output = Path.Combine(root, "float-out");

        var result = await RunPackAsync(mock.Project, manifest, output, mock.Runner, ["--key", keyPath, "--signed-by", "reeve"]);

        result.ExitCode.Should().Be(1);
        result.Error.Should().Contain("0.5").And.Contain("$.ratio").And.Contain("integer");
        Directory.Exists(output).Should().BeFalse();
    }

    [Theory]
    [InlineData("192.168.1.20", true)]
    [InlineData("[fd00::20]:8443", true)]
    [InlineData("::ffff:192.168.1.20", true)]
    [InlineData("\uFF11\uFF19\uFF12.\uFF11\uFF16\uFF18.\uFF11.\uFF12\uFF10", true)]
    [InlineData("api.example.com:8443", false)]
    public async Task A_fixed_host_that_names_an_ip_address_is_refused_and_leaves_no_output(string host, bool refused)
    {
        var mock = new MockPack(root, FixtureFramework);
        var manifest = await WriteHostTokenManifestAsync("address", "fixture", host, "1.0.0");
        var output = Path.Combine(root, "address-out");

        var result = await RunPackAsync(mock.Project, manifest, output, runner: mock.Runner);

        if (refused)
        {
            result.ExitCode.Should().Be(1);
            result.Error.Should().Contain("(invalid_manifest)");
            Directory.Exists(output).Should().BeFalse();
        }
        else
        {
            result.ExitCode.Should().Be(0, result.Error);
            mock.Publishes.Should().ContainSingle();
        }
    }

    [Fact]
    public async Task A_build_that_cannot_be_loaded_is_refused_as_not_loadable()
    {
        var mock = new MockPack(root, FixtureFramework) { EntryAssembly = HostTokenPlugin("fixture", foreignPlatform: true) };
        var manifest = await WriteHostTokenManifestAsync("garbage", "fixture", "config:Address:host", "1.0.0");
        var output = Path.Combine(root, "garbage-out");

        var result = await RunPackAsync(mock.Project, manifest, output, runner: mock.Runner);

        result.ExitCode.Should().Be(1);
        result.Error.Should().Contain("not_loadable").And.MatchRegex(@"\(FileLoadException\)\. \S");
        Directory.Exists(output).Should().BeFalse();
    }

    [Fact]
    public async Task A_registration_that_throws_is_reported_as_a_registration_failure_not_a_missing_factory()
    {
        var mock = new MockPack(root, FixtureFramework) { EntryAssembly = HostTokenPlugin("fixture", registrationThrows: true) };
        var manifest = await WriteHostTokenManifestAsync("throwing", "fixture", "config:Address:host", "1.0.0");
        var output = Path.Combine(root, "throwing-out");

        var result = await RunPackAsync(mock.Project, manifest, output, runner: mock.Runner);

        result.ExitCode.Should().Be(1);
        result.Error.Should().Contain("factory_failed").And.Contain("registration fault")
            .And.NotContain("type_not_found");
        Directory.Exists(output).Should().BeFalse();
    }

    [Theory]
    [InlineData("1.99.0", true)]
    [InlineData("1.0.0", false)]
    public async Task A_build_on_a_newer_sdk_than_the_tool_is_refused_before_it_is_loaded(string sdkVersion, bool refused)
    {
        var mock = new MockPack(root, FixtureFramework) { EntryAssembly = HostTokenPlugin("fixture"), SdkVersion = sdkVersion };
        var manifest = await WriteHostTokenManifestAsync("newer-sdk", "fixture", "config:Address:host", "1.0.0");
        var output = Path.Combine(root, "newer-sdk-out");

        var result = await RunPackAsync(mock.Project, manifest, output, runner: mock.Runner);

        if (refused)
        {
            result.ExitCode.Should().Be(1);
            result.Error.Should().Contain("Update reeve-plugindev").And.NotContain(nameof(PluginConfigHostTokenFault.Uninspectable));
            Directory.Exists(output).Should().BeFalse();
        }
        else
        {
            result.ExitCode.Should().Be(0, result.Error);
        }
    }

    [Fact]
    public async Task A_multi_framework_pack_is_refused_when_one_build_does_not_back_the_token()
    {
        var mock = new MockPack(root, $"{FixtureFramework};{NextFramework}")
        {
            EntryAssemblies = new Dictionary<string, byte[]>
            {
                [FixtureFramework] = HostTokenPlugin("fixture"),
                [NextFramework] = HostTokenPlugin("other-type"),
            },
        };
        var manifest = await WriteHostTokenManifestAsync("multi", "fixture", "config:Address:host", "1.0.0");
        var output = Path.Combine(root, "multi-out");

        var result = await RunPackAsync(mock.Project, manifest, output, runner: mock.Runner);

        result.ExitCode.Should().Be(1);
        result.Error.Should().Contain($"{NextFramework} build").And.Contain("type_not_found")
            .And.NotContain($"{FixtureFramework} build");
        Directory.Exists(output).Should().BeFalse();
    }

    [Theory]
    [InlineData("fixture", "config:Address:host", null)]
    [InlineData("fixture", "config:secret:url", null)]
    [InlineData("fixture", "config:Missing:host", "UndeclaredField")]
    [InlineData("fixture", "config:Port:host", "UnsupportedFieldType")]
    [InlineData("fixture", "config:Address:ip", "invalid_manifest")]
    public async Task A_config_host_token_must_name_one_text_or_password_field_of_the_built_factory(
        string manifestTypeId, string token, string? refusal)
    {
        var mock = new MockPack(root, FixtureFramework) { EntryAssembly = HostTokenPlugin("fixture") };
        var manifest = await WriteHostTokenManifestAsync("field", manifestTypeId, token, "1.0.0");
        var output = Path.Combine(root, "field-out");

        var result = await RunPackAsync(mock.Project, manifest, output, runner: mock.Runner);

        if (refusal is null)
        {
            result.ExitCode.Should().Be(0, result.Error);
            File.ReadAllText(Path.Combine(output, "reeve-plugin.json")).Should().Contain(token);
        }
        else
        {
            result.ExitCode.Should().Be(1);
            result.Error.Should().Contain(refusal);
            Directory.Exists(output).Should().BeFalse();
        }
    }

    [Fact]
    public async Task A_config_host_token_of_a_type_the_build_does_not_export_is_refused_as_a_missing_type()
    {
        var mock = new MockPack(root, FixtureFramework) { EntryAssembly = HostTokenPlugin("fixture") };
        var manifest = await WriteHostTokenManifestAsync("other", "other-type", "config:Address:host", "1.0.0");
        var output = Path.Combine(root, "other-out");

        var result = await RunPackAsync(mock.Project, manifest, output, runner: mock.Runner);

        result.ExitCode.Should().Be(1);
        result.Error.Should().Contain("type_not_found");
        Directory.Exists(output).Should().BeFalse();
    }

    [Fact]
    public async Task Pack_writes_what_the_build_declares_into_the_packed_manifest()
    {
        var mock = new MockPack(root, FixtureFramework) { EntryAssembly = DeclaredPlugin("fixture", "Declared fixture", fields: 2, matcher: true) };
        var output = Path.Combine(root, "declared-out");

        var result = await RunPackAsync(mock.Project, mock.Manifest, output, runner: mock.Runner);

        result.ExitCode.Should().Be(0, result.Error);
        var packed = PluginManifestReader.Read(await File.ReadAllTextAsync(Path.Combine(output, "reeve-plugin.json")), _ => null);
        packed.DeclaredProblem.Should().BeNull();
        packed.Declared.Should().NotBeNull();
        packed.Declared!.Factory!.ConfigurationSchema.Should().HaveCount(2);
        packed.Declared.Factory.DiscoveryMatchers.Should().ContainSingle();
        var described = new PluginTypeDescriber().Describe(
            Path.Combine(output, FixtureFramework, "FixturePlugin.dll"), "fixture");
        PluginDeclarations.FirstDifference(PluginDeclarations.Of(described), packed.Declared).Should().BeNull();
    }

    [Fact]
    public async Task Pack_leaves_the_source_manifest_as_it_was()
    {
        var mock = new MockPack(root, FixtureFramework) { EntryAssembly = DeclaredPlugin("fixture", "Declared fixture") };
        var manifest = mock.Manifest;
        var before = await File.ReadAllBytesAsync(manifest);

        var result = await RunPackAsync(mock.Project, manifest, Path.Combine(root, "source-out"), runner: mock.Runner);

        result.ExitCode.Should().Be(0, result.Error);
        (await File.ReadAllBytesAsync(manifest)).Should().Equal(before);
    }

    [Fact]
    public async Task Pack_refuses_frameworks_whose_builds_declare_differently()
    {
        var mock = new MockPack(root, $"{FixtureFramework};{NextFramework}")
        {
            EntryAssemblies = new Dictionary<string, byte[]>
            {
                [FixtureFramework] = DeclaredPlugin("fixture", "Declared fixture", description: "First description"),
                [NextFramework] = DeclaredPlugin("fixture", "Declared fixture", description: "Second description"),
            },
        };
        var output = Path.Combine(root, "variant-out");

        var result = await RunPackAsync(mock.Project, mock.Manifest, output, runner: mock.Runner);

        result.ExitCode.Should().Be(1);
        result.Error.Should().Contain(FixtureFramework).And.Contain(NextFramework).And.Contain("factory.description")
            .And.NotContain("First description").And.NotContain("Second description");
        Directory.Exists(output).Should().BeFalse();
    }

    [Fact]
    public async Task Pack_refuses_a_factory_whose_type_id_is_not_the_manifest_s()
    {
        var mock = new MockPack(root, FixtureFramework) { EntryAssembly = DeclaredPlugin("another-type", "Declared fixture") };
        var output = Path.Combine(root, "type-out");

        var result = await RunPackAsync(mock.Project, mock.Manifest, output, runner: mock.Runner);

        result.ExitCode.Should().Be(1);
        result.Error.Should().Contain("pack:").And.Contain("type_not_found");
        Directory.Exists(output).Should().BeFalse();
    }

    [Fact]
    public async Task Pack_refuses_a_manifest_without_a_plugin_type_id_before_publishing()
    {
        var mock = new MockPack(root, FixtureFramework);
        var manifest = Path.Combine(root, "untyped-reeve-plugin.json");
        await File.WriteAllTextAsync(manifest, """
            { "displayName": "Fixture", "version": "1.0.0", "dllAssetName": "FixturePlugin.dll", "minSdkVersion": "1.0.0" }
            """);

        var result = await RunPackAsync(mock.Project, manifest, Path.Combine(root, "untyped-out"), runner: mock.Runner);

        result.ExitCode.Should().Be(1);
        result.Error.Should().Contain("pluginTypeId");
        mock.Publishes.Should().BeEmpty();
    }

    [Fact]
    public async Task Pack_refuses_a_build_that_needs_an_assembly_only_the_tool_has()
    {
        var mock = new MockPack(root, FixtureFramework)
        {
            EntryAssembly = DeclaredPlugin("fixture", "Tool bound", members: "public object Probe => new Reeve.PluginDev.StandardErrorLoggerProvider();"),
        };
        var output = Path.Combine(root, "tool-bound-out");

        var result = await RunPackAsync(mock.Project, mock.Manifest, output, runner: mock.Runner);

        result.ExitCode.Should().Be(1);
        result.Error.Should().Contain("reeve-plugindev").And.Contain("neither among its files nor provided by the plugin host");
        Directory.Exists(output).Should().BeFalse();
    }

    [Fact]
    public async Task Pack_refuses_a_declaration_the_backend_would_refuse()
    {
        var mock = new MockPack(root, FixtureFramework) { EntryAssembly = DeclaredPlugin("fixture", "Declared fixture", fields: 2, sameFieldName: true) };
        var output = Path.Combine(root, "refused-declaration-out");

        var result = await RunPackAsync(mock.Project, mock.Manifest, output, runner: mock.Runner);

        result.ExitCode.Should().Be(1);
        result.Error.Should().Contain("invalid_declaration:");
        Directory.Exists(output).Should().BeFalse();
    }

    [Fact]
    public async Task Pack_publishes_with_the_build_step_that_declares_switched_off()
    {
        var mock = new MockPack(root, $"{FixtureFramework};{NextFramework}");

        var result = await RunPackAsync(mock.Project, mock.Manifest, Path.Combine(root, "switched-off"), runner: mock.Runner);

        result.ExitCode.Should().Be(0, result.Error);
        mock.Publishes.Should().HaveCount(2).And.OnlyContain(call => call.Contains("-p:ReeveDeclareOnBuild=false"));
    }

    [Fact]
    public async Task Pack_refuses_a_manifest_it_would_write_over_one_mebibyte()
    {
        var mock = new MockPack(root, FixtureFramework);
        var manifest = Path.Combine(root, "large-reeve-plugin.json");
        await File.WriteAllTextAsync(manifest, $$"""
            { "pluginTypeId": "fixture", "displayName": "Fixture", "version": "1.0.0", "dllAssetName": "FixturePlugin.dll",
              "minSdkVersion": "1.0.0", "notes": "{{new string('x', 1024 * 1024)}}" }
            """);
        var output = Path.Combine(root, "large-out");

        var result = await RunPackAsync(mock.Project, manifest, output, runner: mock.Runner);

        result.ExitCode.Should().Be(1);
        result.Error.Should().Contain("pack: manifest_too_large:");
        Directory.Exists(output).Should().BeFalse();
    }

    [Fact]
    public async Task Output_that_is_not_what_msbuild_reports_is_a_refusal_not_a_crash()
    {
        var mock = new MockPack(root, FixtureFramework);

        var result = await RunPackAsync(mock.Project, mock.Manifest, Path.Combine(root, "malformed"),
            runner: (_, _, _) => Task.FromResult("{}"));

        result.ExitCode.Should().Be(1);
        result.Error.Should().StartWith("pack:");
    }

    [Fact]
    public async Task An_output_directory_holding_the_committed_manifest_is_never_replaced()
    {
        var mock = new MockPack(root, FixtureFramework);
        var folder = Path.Combine(root, "committed");
        Directory.CreateDirectory(folder);
        var manifest = Path.Combine(folder, "reeve-plugin.json");
        await WriteManifestAsync(manifest, "1.0.0");
        var before = await File.ReadAllTextAsync(manifest);

        var result = await RunPackAsync(mock.Project, manifest, folder, runner: mock.Runner);

        result.ExitCode.Should().Be(1);
        result.Error.Should().Contain("committed manifest");
        (await File.ReadAllTextAsync(manifest)).Should().Be(before);
    }

    private static Task<T> WithTagAsync<T>(string? tag, Func<Task<T>> body) =>
        WithRefAsync(tag, tag is null ? null : "tag", body);

    private static Task<T> WithRefAsync<T>(string? name, string? type, Func<Task<T>> body) =>
        WithEnvironmentAsync("GITHUB_REF_TYPE", type, () => WithEnvironmentAsync("GITHUB_REF_NAME", name, body));

    private Task<(string KeyPath, string PublicKey)> CreateKeyAsync(string name) => PackHarness.CreateKeyAsync(root, name);

    private static List<TarEntry> ReadTar(string path)
    {
        using var reader = new TarReader(File.OpenRead(path));
        var entries = new List<TarEntry>();
        while (reader.GetNextEntry() is { } entry) entries.Add(entry);
        return entries;
    }

    private async Task<string> WriteHostTokenManifestAsync(string name, string pluginTypeId, string token, string floor, string? extraField = null)
    {
        var path = Path.Combine(root, name + "-reeve-plugin.json");
        var extra = extraField is null ? "" : ", " + extraField;
        await File.WriteAllTextAsync(path, $$"""
            { "pluginTypeId": "{{pluginTypeId}}", "displayName": "Fixture", "version": "1.0.0", "dllAssetName": "FixturePlugin.dll",
              "minSdkVersion": "{{floor}}", "permissions": ["http.outbound"], "hosts": ["{{token}}"]{{extra}} }
            """);
        return path;
    }

    private static byte[] HostTokenPlugin(string pluginTypeId, bool registrationThrows = false, bool foreignPlatform = false)
    {
        var source = $$"""
            using Reeve.PluginAbstractions;
            public sealed class HostTokenFactory : IPluginFactory
            {
                public string PluginTypeId => "{{pluginTypeId}}";
                public string DisplayName => "Host token fixture";
                public string Description => "Host token fixture";
                public PluginCategory Category => PluginCategory.Input;
                public System.Collections.Generic.IReadOnlyCollection<PluginConfigField> ConfigurationSchema =>
                [
                    new("Address", "Address", PluginConfigFieldType.Text, false, false, null, null),
                    new("Secret", "Secret", PluginConfigFieldType.Password, false, true, null, null),
                    new("Port", "Port", PluginConfigFieldType.Integer, false, false, null, null),
                ];
                public IReevePlugin Create(System.Guid instanceId, System.Collections.Generic.IReadOnlyDictionary<string, string> config, IPluginHostServices host)
                    => throw new System.NotSupportedException();
            }
            public sealed class HostTokenRegistration : IPluginRegistration
            {
                public System.Collections.Generic.IReadOnlyCollection<IPluginFactory> GetPluginFactories() =>
                    {{(registrationThrows ? "throw new System.InvalidOperationException(\"registration fault\")" : "[new HostTokenFactory()]")}};
            }
            """;
        return CompiledAssemblies.Compile("FixturePlugin", source, foreignPlatform
            ? System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture == System.Runtime.InteropServices.Architecture.X86 ? Platform.X64 : Platform.X86
            : Platform.AnyCpu);
    }

    private static byte[] DeclaredPlugin(string pluginTypeId, string displayName, string description = "Declared", int fields = 0,
        bool matcher = false, bool sameFieldName = false, string members = "")
    {
        var schema = string.Join(",\n", Enumerable.Range(0, fields).Select(index =>
            $"new PluginConfigField(\"{(sameFieldName ? "Field" : "Field" + index)}\", \"Field {index}\", PluginConfigFieldType.Text, false, false, null, null)"));
        var matchers = matcher
            ? "[new Reeve.PluginAbstractions.Discovery.PluginDiscoveryMatcher(\"mdns\", new System.Collections.Generic.Dictionary<string, string> { [\"service\"] = \"_declared._tcp\" })]"
            : "[]";
        var source = $$"""
            using Reeve.PluginAbstractions;
            public sealed class DeclaredFactory : IPluginFactory
            {
                public string PluginTypeId => "{{pluginTypeId}}";
                public string DisplayName => "{{displayName}}";
                public string Description => "{{description}}";
                public PluginCategory Category => PluginCategory.Input;
                public System.Collections.Generic.IReadOnlyCollection<PluginConfigField> ConfigurationSchema => [{{schema}}];
                public System.Collections.Generic.IReadOnlyList<Reeve.PluginAbstractions.Discovery.PluginDiscoveryMatcher> DiscoveryMatchers => {{matchers}};
                {{members}}
                public IReevePlugin Create(System.Guid instanceId, System.Collections.Generic.IReadOnlyDictionary<string, string> config, IPluginHostServices host)
                    => throw new System.NotSupportedException();
            }
            public sealed class DeclaredRegistration : IPluginRegistration
            {
                public System.Collections.Generic.IReadOnlyCollection<IPluginFactory> GetPluginFactories() => [new DeclaredFactory()];
            }
            """;
        return CompiledAssemblies.Compile("FixturePlugin", source);
    }

    [Fact]
    public async Task A_missing_project_file_is_refused()
    {
        var mock = new MockPack(root, FixtureFramework);
        var missing = Path.Combine(root, "absent", "Fixture.csproj");

        var result = await RunPackAsync(missing, mock.Manifest, Path.Combine(root, "no-project-out"), mock.Runner);

        result.ExitCode.Should().Be(1);
        result.Error.Should().Contain($"Project file not found: {missing}");
        mock.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task A_missing_manifest_file_is_refused()
    {
        var mock = new MockPack(root, FixtureFramework);
        var missing = Path.Combine(root, "absent-reeve-plugin.json");

        var result = await RunPackAsync(mock.Project, missing, Path.Combine(root, "no-manifest-out"), mock.Runner);

        result.ExitCode.Should().Be(1);
        result.Error.Should().Contain($"Plugin manifest not found: {missing}");
        mock.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task A_manifest_that_is_not_a_json_object_is_refused()
    {
        var mock = new MockPack(root, FixtureFramework);
        var manifest = Path.Combine(root, "null-reeve-plugin.json");
        await File.WriteAllTextAsync(manifest, "null");

        var result = await RunPackAsync(mock.Project, manifest, Path.Combine(root, "null-out"), mock.Runner);

        result.ExitCode.Should().Be(1);
        result.Error.Should().Contain("The plugin manifest must be a JSON object.");
        mock.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task A_dll_asset_name_with_a_directory_is_refused_before_anything_is_built()
    {
        var mock = new MockPack(root, FixtureFramework);
        var manifest = Path.Combine(root, "nested-reeve-plugin.json");
        await File.WriteAllTextAsync(manifest, """
            { "pluginTypeId": "fixture", "displayName": "Fixture", "version": "1.0.0", "dllAssetName": "bin/FixturePlugin.dll", "minSdkVersion": "1.0.0" }
            """);

        var result = await RunPackAsync(mock.Project, manifest, Path.Combine(root, "nested-out"), mock.Runner);

        result.ExitCode.Should().Be(1);
        result.Error.Should().Contain("dllAssetName must be a file name without directory components.");
        mock.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task A_signing_key_file_that_does_not_exist_is_refused_before_anything_is_built()
    {
        var mock = new MockPack(root, FixtureFramework);
        var missing = Path.Combine(root, "absent-key.pem");

        var result = await RunPackAsync(mock.Project, mock.Manifest, Path.Combine(root, "no-key-out"), mock.Runner, ["--key", missing, "--signed-by", "reeve"]);

        result.ExitCode.Should().Be(1);
        result.Error.Should().Contain($"Signing key file not found: {missing}");
        mock.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task A_project_that_evaluates_no_target_framework_is_refused()
    {
        var mock = new MockPack(root, "");

        var result = await RunPackAsync(mock.Project, mock.Manifest, Path.Combine(root, "no-tfm-out"), mock.Runner);

        result.ExitCode.Should().Be(1);
        result.Error.Should().Contain("The project has no evaluated TargetFrameworks or TargetFramework.");
        mock.Publishes.Should().BeEmpty();
    }

    [Fact]
    public async Task A_target_framework_list_with_a_duplicate_is_refused()
    {
        var mock = new MockPack(root, $"{FixtureFramework};{FixtureFramework}");

        var result = await RunPackAsync(mock.Project, mock.Manifest, Path.Combine(root, "dup-tfm-out"), mock.Runner);

        result.ExitCode.Should().Be(1);
        result.Error.Should().Contain("The evaluated target framework list contains duplicates.");
        mock.Publishes.Should().BeEmpty();
    }

    [Theory]
    [InlineData("netstandard2.0")]
    [InlineData("net11.0-windows")]
    [InlineData("net11")]
    public async Task A_target_framework_that_is_not_netN_dot_0_is_refused(string framework)
    {
        var mock = new MockPack(root, $"{FixtureFramework};{framework}");

        var result = await RunPackAsync(mock.Project, mock.Manifest, Path.Combine(root, "odd-tfm-out"), mock.Runner);

        result.ExitCode.Should().Be(1);
        result.Error.Should().Contain($"Unsupported target framework '{framework}'; expected netN.0.");
        mock.Publishes.Should().BeEmpty();
    }

    [Fact]
    public async Task Builds_are_published_and_listed_in_ordinal_framework_order_whatever_order_the_project_names_them()
    {
        var mock = new MockPack(root, $"{NextFramework};{FixtureFramework}");
        var output = Path.Combine(root, "ordered-out");

        var result = await RunPackAsync(mock.Project, mock.Manifest, output, mock.Runner);

        result.ExitCode.Should().Be(0, result.Error);
        var expected = new[] { FixtureFramework, NextFramework }.Order(StringComparer.Ordinal).ToArray();
        mock.PublishDirectories.Select(Path.GetFileName).Should().Equal(expected);
        JsonElement.Parse(await File.ReadAllTextAsync(Path.Combine(output, "reeve-plugin.json"))).GetProperty("builds").EnumerateArray()
            .Select(build => build.GetProperty("targetFramework").GetString()).Should().Equal(expected);
    }

    [Fact]
    public async Task An_output_path_that_is_a_file_is_refused_and_left_alone()
    {
        var mock = new MockPack(root, FixtureFramework);
        var output = Path.Combine(root, "output-is-a-file");
        await File.WriteAllTextAsync(output, "keep");

        var result = await RunPackAsync(mock.Project, mock.Manifest, output, mock.Runner);

        result.ExitCode.Should().Be(1);
        result.Error.Should().Contain($"The output path is a file: {output}");
        (await File.ReadAllTextAsync(output)).Should().Be("keep");
        mock.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task A_host_shared_list_that_does_not_exist_is_refused()
    {
        var mock = new MockPack(root, FixtureFramework);
        File.Delete(mock.SharedListPath);
        var output = Path.Combine(root, "no-list-out");

        var result = await RunPackAsync(mock.Project, mock.Manifest, output, mock.Runner);

        result.ExitCode.Should().Be(1);
        result.Error.Should().Contain($"Reeve.PluginAbstractions did not resolve its host-shared assembly list for {FixtureFramework}.");
        Directory.Exists(output).Should().BeFalse();
    }

    [Theory]
    [InlineData("")]
    [InlineData("\n   \n# only a comment\n")]
    public async Task A_host_shared_list_with_no_entry_is_refused(string content)
    {
        var mock = new MockPack(root, FixtureFramework);
        await File.WriteAllTextAsync(mock.SharedListPath, content);
        var output = Path.Combine(root, "empty-list-out");

        var result = await RunPackAsync(mock.Project, mock.Manifest, output, mock.Runner);

        result.ExitCode.Should().Be(1);
        result.Error.Should().Contain($"The resolved host-shared assembly list for {FixtureFramework} is empty.");
        Directory.Exists(output).Should().BeFalse();
    }

    [Fact]
    public async Task A_host_shared_list_ignores_blank_lines_comments_and_padding()
    {
        var mock = new MockPack(root, FixtureFramework);
        await File.WriteAllTextAsync(mock.SharedListPath,
            "# provided by the host\n\n  Reeve.PluginAbstractions  \n# more\nMicrosoft.Extensions.Logging.Abstractions\n\tReeveWorkflow.Abstractions\n");
        var output = Path.Combine(root, "padded-list-out");

        var result = await RunPackAsync(mock.Project, mock.Manifest, output, mock.Runner);

        result.ExitCode.Should().Be(0, result.Error);
        File.Exists(Path.Combine(output, FixtureFramework, "Reeve.PluginAbstractions.dll")).Should().BeFalse();
        File.Exists(Path.Combine(output, FixtureFramework, "Sodium.Only.dll")).Should().BeFalse();
        File.Exists(Path.Combine(output, FixtureFramework, "Direct.Package.dll")).Should().BeTrue();
    }

    [Fact]
    public async Task A_publish_without_a_deps_json_is_refused()
    {
        var mock = new MockPack(root, FixtureFramework)
        {
            AfterPublish = output => { File.Delete(Path.Combine(output, "FixturePlugin.deps.json")); return Task.CompletedTask; }
        };
        var output = Path.Combine(root, "no-deps-out");

        var result = await RunPackAsync(mock.Project, mock.Manifest, output, mock.Runner);

        result.ExitCode.Should().Be(1);
        result.Error.Should().Contain($"Publish for {FixtureFramework} did not produce its deps.json.");
        Directory.Exists(output).Should().BeFalse();
    }

    [Fact]
    public async Task A_publish_without_the_plugin_assembly_is_refused()
    {
        var mock = new MockPack(root, FixtureFramework)
        {
            AfterPublish = output => { File.Delete(Path.Combine(output, "FixturePlugin.dll")); return Task.CompletedTask; }
        };
        var output = Path.Combine(root, "no-dll-out");

        var result = await RunPackAsync(mock.Project, mock.Manifest, output, mock.Runner);

        result.ExitCode.Should().Be(1);
        result.Error.Should().Contain("FixturePlugin.dll is not in the layer");
        Directory.Exists(output).Should().BeFalse();
    }

    [Fact]
    public async Task A_deps_json_that_does_not_list_the_plugin_is_refused()
    {
        var mock = new MockPack(root, FixtureFramework)
        {
            DepsOverride = """
                {"runtimeTarget":{"name":"target","signature":""},
                 "libraries":{"Reeve.PluginAbstractions/1.0.0":{"type":"package"}},
                 "targets":{"target":{"Reeve.PluginAbstractions/1.0.0":{"runtime":{"lib/x/Reeve.PluginAbstractions.dll":{}}}}}}
                """
        };
        var output = Path.Combine(root, "no-root-out");

        var result = await RunPackAsync(mock.Project, mock.Manifest, output, mock.Runner);

        result.ExitCode.Should().Be(1);
        result.Error.Should().Contain("FixturePlugin does not appear in its own deps.json targets.");
        Directory.Exists(output).Should().BeFalse();
    }

    [Fact]
    public async Task A_deps_json_that_shows_no_host_shared_package_is_refused_rather_than_stripped_to_nothing()
    {
        var mock = new MockPack(root, FixtureFramework)
        {
            DepsOverride = """
                {"runtimeTarget":{"name":"target","signature":""},
                 "libraries":{"FixturePlugin/1.0.0":{"type":"project"},"Direct.Package/1.0.0":{"type":"package"}},
                 "targets":{"target":{
                  "FixturePlugin/1.0.0":{"dependencies":{"Direct.Package":"1.0.0"},"runtime":{"FixturePlugin.dll":{}}},
                  "Direct.Package/1.0.0":{"runtime":{"lib/x/Direct.Package.dll":{}}}}}}
                """
        };
        var output = Path.Combine(root, "no-barrier-out");

        var result = await RunPackAsync(mock.Project, mock.Manifest, output, mock.Runner);

        result.ExitCode.Should().Be(1);
        result.Error.Should().Contain("No host-shared package is visible in the deps.json, so the strip would be a silent no-op.");
        Directory.Exists(output).Should().BeFalse();
    }

    [Fact]
    public async Task The_strip_removes_native_assets_only_a_host_shared_package_owns_and_the_directories_it_empties()
    {
        var mock = new MockPack(root, FixtureFramework)
        {
            ExtraFiles = new Dictionary<string, byte[]>
            {
                ["runtimes/osx-arm64/native/libsodium.bin"] = [1],
                ["runtimes/linux-x64/native/libdirect.bin"] = [2],
                ["direct.bin"] = [3],
                ["unowned.txt"] = [4]
            },
            DepsOverride = """
                {"runtimeTarget":{"name":"target","signature":""},
                 "libraries":{
                  "FixturePlugin/1.0.0":{"type":"project"},
                  "Reeve.PluginAbstractions/1.0.0":{"type":"package"},
                  "Sodium.Only/1.0.0":{"type":"package"},
                  "Direct.Package/1.0.0":{"type":"package"}},
                 "targets":{"target":{
                  "FixturePlugin/1.0.0":{"dependencies":{"Reeve.PluginAbstractions":"1.0.0","Direct.Package":"1.0.0"},"runtime":{"FixturePlugin.dll":{}}},
                  "Reeve.PluginAbstractions/1.0.0":{"dependencies":{"Sodium.Only":"1.0.0"},"runtime":{"lib/x/Reeve.PluginAbstractions.dll":{}}},
                  "Sodium.Only/1.0.0":{"runtime":{"lib/x/Sodium.Only.dll":{}},"runtimeTargets":{"runtimes/osx-arm64/native/libsodium.bin":{"rid":"osx-arm64","assetType":"native"}}},
                  "Direct.Package/1.0.0":{"runtime":{"lib/x/Direct.Package.dll":{}},"native":{"native/direct.bin":{}},
                   "runtimeTargets":{"runtimes/linux-x64/native/libdirect.bin":{"rid":"linux-x64","assetType":"native"}}}}}}
                """
        };
        var output = Path.Combine(root, "native-out");

        var result = await RunPackAsync(mock.Project, mock.Manifest, output, mock.Runner);

        result.ExitCode.Should().Be(0, result.Error);
        var published = Path.Combine(output, FixtureFramework);
        File.Exists(Path.Combine(published, "runtimes", "linux-x64", "native", "libdirect.bin")).Should().BeTrue();
        File.Exists(Path.Combine(published, "direct.bin")).Should().BeTrue();
        File.Exists(Path.Combine(published, "unowned.txt")).Should().BeTrue();
        File.Exists(Path.Combine(published, "Sodium.Only.dll")).Should().BeFalse();
        Directory.Exists(Path.Combine(published, "runtimes", "osx-arm64")).Should().BeFalse();
    }

    [Fact]
    public async Task A_plugin_assembly_that_is_not_a_readable_assembly_is_refused_by_the_closure_check()
    {
        var mock = new MockPack(root, FixtureFramework) { EntryAssembly = Encoding.UTF8.GetBytes("this is not an assembly") };
        var output = Path.Combine(root, "garbage-dll-out");

        var result = await RunPackAsync(mock.Project, mock.Manifest, output, mock.Runner);

        result.ExitCode.Should().Be(1);
        result.Error.Should().Contain("FixturePlugin.dll is not a readable assembly").And.Contain("so the layer cannot be verified.");
        Directory.Exists(output).Should().BeFalse();
    }

    [Fact]
    public async Task A_plugin_assembly_whose_references_are_all_host_shared_cannot_be_verified()
    {
        var mock = new MockPack(root, FixtureFramework);
        await File.AppendAllTextAsync(mock.SharedListPath, "System.Private.CoreLib\n");
        var output = Path.Combine(root, "no-refs-out");

        var result = await RunPackAsync(mock.Project, mock.Manifest, output, mock.Runner);

        result.ExitCode.Should().Be(1);
        result.Error.Should().Contain("FixturePlugin.dll declares no assembly references, so the layer cannot be verified.");
        Directory.Exists(output).Should().BeFalse();
    }

    [Fact]
    public async Task A_plugin_that_references_an_assembly_the_strip_removed_is_refused_and_names_it()
    {
        var referenced = Path.Combine(root, "Sodium.Only.dll");
        await File.WriteAllBytesAsync(referenced, CompiledAssemblies.Compile("Sodium.Only", "public class Sodium { }"));
        var plugin = CompiledAssemblies.Compile("FixturePlugin", "public class Uses { public Sodium Held; }", extraReferences: [referenced]);
        var mock = new MockPack(root, FixtureFramework) { EntryAssembly = plugin };
        var output = Path.Combine(root, "stripped-ref-out");

        var result = await RunPackAsync(mock.Project, mock.Manifest, output, mock.Runner);

        result.ExitCode.Should().Be(1);
        result.Error.Should().Contain("The strip removed assemblies the plugin's IL references: Sodium.Only");
        Directory.Exists(output).Should().BeFalse();
    }

    [Theory]
    [InlineData("runtime", false, "referenced directly as package Logging.Pkg 1.0.0.")]
    [InlineData("runtimeTargets", false, "referenced directly as package Logging.Pkg 1.0.0.")]
    [InlineData("runtime", true, "pulled in by package Direct.Package 1.0.0 (Direct.Package 1.0.0 -> Logging.Pkg 1.0.0).")]
    public async Task A_host_shared_assembly_above_what_the_framework_provides_is_refused_with_the_package_that_pulled_it(
        string assetKind, bool throughIntermediate, string expectedChain)
    {
        var pluginDependencies = throughIntermediate
            ? "\"Reeve.PluginAbstractions\":\"1.0.0\",\"Direct.Package\":\"1.0.0\""
            : "\"Reeve.PluginAbstractions\":\"1.0.0\",\"Logging.Pkg\":\"1.0.0\"";
        var directDependencies = throughIntermediate ? "\"dependencies\":{\"Logging.Pkg\":\"1.0.0\"}," : "";
        var mock = new MockPack(root, FixtureFramework)
        {
            DepsOverride = """
                {"runtimeTarget":{"name":"target","signature":""},
                 "libraries":{
                  "FixturePlugin/1.0.0":{"type":"project"},
                  "Reeve.PluginAbstractions/1.0.0":{"type":"package"},
                  "Direct.Package/1.0.0":{"type":"package"},
                  "Logging.Pkg/1.0.0":{"type":"package"}},
                 "targets":{"target":{
                  "FixturePlugin/1.0.0":{"dependencies":{__PLUGIN__},"runtime":{"FixturePlugin.dll":{}}},
                  "Reeve.PluginAbstractions/1.0.0":{"runtime":{"lib/x/Reeve.PluginAbstractions.dll":{}}},
                  "Direct.Package/1.0.0":{__DIRECT__"runtime":{"lib/x/Direct.Package.dll":{}}},
                  "Logging.Pkg/1.0.0":{"__KIND__":{"lib/x/Microsoft.Extensions.Logging.Abstractions.dll":{"assemblyVersion":"99.0.0.0"}}}}}}
                """
                .Replace("__PLUGIN__", pluginDependencies).Replace("__DIRECT__", directDependencies).Replace("__KIND__", assetKind)
        };
        var output = Path.Combine(root, "newer-shared-out");

        var result = await RunPackAsync(mock.Project, mock.Manifest, output, mock.Runner);

        result.ExitCode.Should().Be(1);
        result.Error.Should().Contain($"{FixtureFramework} references host-shared assembly Microsoft.Extensions.Logging.Abstractions 99.0.0.0, above the {FixtureMajor}.0.0.0 its framework provides: {expectedChain}");
        Directory.Exists(output).Should().BeFalse();
    }

    [Fact]
    public async Task A_host_shared_assembly_from_a_project_reference_is_not_held_to_the_framework()
    {
        var mock = new MockPack(root, FixtureFramework)
        {
            DepsOverride = """
                {"runtimeTarget":{"name":"target","signature":""},
                 "libraries":{
                  "FixturePlugin/1.0.0":{"type":"project"},
                  "Reeve.PluginAbstractions/1.0.0":{"type":"package"},
                  "Logging.Project/1.0.0":{"type":"project"}},
                 "targets":{"target":{
                  "FixturePlugin/1.0.0":{"dependencies":{"Reeve.PluginAbstractions":"1.0.0","Logging.Project":"1.0.0"},"runtime":{"FixturePlugin.dll":{}}},
                  "Reeve.PluginAbstractions/1.0.0":{"runtime":{"lib/x/Reeve.PluginAbstractions.dll":{}}},
                  "Logging.Project/1.0.0":{"runtime":{"Logging.Project.dll":{"assemblyVersion":"1.0.0.0"},"lib/x/Microsoft.Extensions.Logging.Abstractions.dll":{"assemblyVersion":"99.0.0.0"}}}}}}
                """
        };

        var result = await RunPackAsync(mock.Project, mock.Manifest, Path.Combine(root, "project-ref-out"), mock.Runner);

        result.ExitCode.Should().Be(0, result.Error);
    }

    private sealed class MockPack
    {
        private readonly string frameworks;
        private readonly string sharedList;
        private readonly string manifestPath;
        private readonly Dictionary<string, byte[]> pluginAssemblies = [];

        public MockPack(string root, string frameworks)
        {
            this.frameworks = frameworks;
            var directory = Path.Combine(root, "mock-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            Project = Path.Combine(directory, "Fixture.csproj");
            manifestPath = Path.Combine(directory, "reeve-plugin.json");
            sharedList = Path.Combine(directory, "HostSharedAssemblies.txt");
            File.WriteAllText(Project, "<Project />");
            File.WriteAllText(sharedList, "Reeve.PluginAbstractions\nMicrosoft.Extensions.Logging.Abstractions\nReeveWorkflow.Abstractions\n");
            Runner = Run;
        }

        public string Project { get; }
        public string Manifest
        {
            get
            {
                WriteManifestAsync(manifestPath, CommittedFloor, ManifestVersion).GetAwaiter().GetResult();
                return manifestPath;
            }
        }
        public string CommittedFloor { get; init; } = "1.0.0";
        public string ManifestVersion { get; init; } = "1.2.3";
        public bool IncludeIndependentlyVersioned { get; init; }
        public bool FailPublish { get; init; }
        public bool WithoutSdk { get; init; }
        public long PaddingBytes { get; init; }
        public IReadOnlyDictionary<string, byte[]> ExtraFiles { get; init; } = new Dictionary<string, byte[]>();
        public byte[]? EntryAssembly { get; init; }
        public IReadOnlyDictionary<string, byte[]>? EntryAssemblies { get; init; }
        public string SdkVersion { get; init; } = "1.0.0";
        public string? DepsOverride { get; init; }
        public Func<string, Task>? AfterPublish { get; init; }
        public string SharedListPath => sharedList;
        public DateTime? PublishedAt { get; set; }
        public PackCommand.ProcessRunner Runner { get; }
        public List<string[]> Calls { get; } = [];
        public IEnumerable<string[]> Publishes => Calls.Where(call => call[0] == "publish");
        public IEnumerable<string> PublishDirectories => Publishes.Select(call => call[Array.IndexOf(call, "--output") + 1]);

        private async Task<string> Run(string file, IEnumerable<string> arguments, string workingDirectory)
        {
            file.Should().Be("dotnet");
            var args = arguments.ToArray();
            Calls.Add(args);
            if (args[0] == "msbuild")
            {
                var framework = args.FirstOrDefault(arg => arg.StartsWith("-property:TargetFramework=", StringComparison.Ordinal))?.Split('=', 2)[1]
                    ?? FixtureFramework;
                return JsonSerializer.Serialize(new
                {
                    Properties = new Dictionary<string, string>
                    {
                        ["TargetFrameworks"] = frameworks,
                        ["TargetFramework"] = frameworks.Length == 0 ? "" : framework,
                        ["ReeveHostSharedAssembliesFile"] = WithoutSdk ? "" : sharedList
                    },
                    Items = new
                    {
                        Reference = new[]
                        {
                            new { Identity = "ref/Microsoft.Extensions.Logging.Abstractions.dll", AssemblyName = "Microsoft.Extensions.Logging.Abstractions",
                                AssemblyVersion = $"{FixtureMajor}.0.0.0", FrameworkReferenceName = "Microsoft.AspNetCore.App" }
                        }
                    }
                });
            }
            args[0].Should().Be("publish");
            if (FailPublish) throw new InvalidOperationException("publish failed");
            var output = args[Array.IndexOf(args, "--output") + 1];
            Directory.CreateDirectory(output);
            var built = args[Array.IndexOf(args, "--framework") + 1];
            if (!pluginAssemblies.TryGetValue(built, out var pluginAssembly))
                pluginAssemblies[built] = pluginAssembly = EntryAssemblies?.GetValueOrDefault(built) ?? EntryAssembly ?? BuildAssembly("FixturePlugin", built);
            await File.WriteAllBytesAsync(Path.Combine(output, "FixturePlugin.dll"), pluginAssembly);
            await File.WriteAllTextAsync(Path.Combine(output, "FixturePlugin.pdb"), "symbols of " + built);
            await File.WriteAllTextAsync(Path.Combine(output, "Direct.Package.PDB"), "symbols of a package");
            foreach (var (relative, content) in ExtraFiles)
            {
                var extra = Path.Combine(output, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(extra)!);
                await File.WriteAllBytesAsync(extra, content);
            }
            foreach (var name in new[] { "Reeve.PluginAbstractions", "Sodium.Only", "Direct.Package", "ReeveWorkflow.Abstractions" })
                await File.WriteAllTextAsync(Path.Combine(output, name + ".dll"), name);
            await File.WriteAllTextAsync(Path.Combine(output, "reeve-plugin.json"), "{}");
            if (PaddingBytes > 0) await using (var padding = File.Create(Path.Combine(output, "padding.bin"))) padding.SetLength(PaddingBytes);
            await File.WriteAllTextAsync(Path.Combine(output, "FixturePlugin.deps.json"), DepsOverride ?? DepsJson());
            if (PublishedAt is { } publishedAt)
                foreach (var written in Directory.EnumerateFiles(output)) File.SetLastWriteTimeUtc(written, publishedAt);
            if (AfterPublish is { } afterPublish) await afterPublish(output);
            return string.Empty;
        }

        private string DepsJson()
        {
            var workflow = IncludeIndependentlyVersioned;
            return """
                {"runtimeTarget":{"name":"target","signature":""},
                 "libraries":{
                  "FixturePlugin/1.0.0":{"type":"project"},
                  "Reeve.PluginAbstractions/__SDK__":{"type":"package"},
                  "Sodium.Only/1.0.0":{"type":"package"},
                  "Direct.Package/1.0.0":{"type":"package"}__LIB__},
                 "targets":{"target":{
                  "FixturePlugin/1.0.0":{"dependencies":{"Reeve.PluginAbstractions":"__SDK__","Direct.Package":"1.0.0"__DEP__},"runtime":{"FixturePlugin.dll":{}}},
                  "Reeve.PluginAbstractions/__SDK__":{"dependencies":{"Sodium.Only":"1.0.0"},"runtime":{"lib/x/Reeve.PluginAbstractions.dll":{"assemblyVersion":"1.0.0.0"}}},
                  "Sodium.Only/1.0.0":{"runtime":{"lib/x/Sodium.Only.dll":{}}},
                  "Direct.Package/1.0.0":{"runtime":{"lib/x/Direct.Package.dll":{}}}__TARGET__
                 }}}
                """
                .Replace("__SDK__", SdkVersion)
                .Replace("__LIB__", workflow ? ",\"ReeveWorkflow.Abstractions/99.0.0\":{\"type\":\"package\"}" : "")
                .Replace("__DEP__", workflow ? ",\"ReeveWorkflow.Abstractions\":\"99.0.0\"" : "")
                .Replace("__TARGET__", workflow ? ",\"ReeveWorkflow.Abstractions/99.0.0\":{\"runtime\":{\"lib/x/ReeveWorkflow.Abstractions.dll\":{\"assemblyVersion\":\"99.0.0.0\"}}}" : "");
        }
    }

}
