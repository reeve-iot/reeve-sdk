using AwesomeAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using System.Reflection;
using System.Reflection.Emit;
using Reeve.PluginDev;
using Reeve.Tests.Shared;

namespace Reeve.PluginDev.Tests;

[Collection("Console")]
public sealed class ValidateSdkVersionTests : IDisposable
{
    private const string Fixture = "PluginWithObserver";

    private readonly string dir =
        Path.Combine(Path.GetTempPath(), "ValidateSdkVersionTests_" + Guid.NewGuid().ToString("N"));

    public ValidateSdkVersionTests() => Directory.CreateDirectory(dir);

    public void Dispose()
    {
        try { Directory.Delete(dir, recursive: true); } catch { }
    }

    private static string ThisRelease() => ValidateCommand.DefaultSdkVersion.Split('+', '-')[0];

    [Fact]
    public async Task A_manifest_that_requires_the_release_the_tool_ships_with_passes_by_default()
    {
        var staged = Path.Combine(dir, "staged");
        Directory.CreateDirectory(staged);
        foreach (var file in Directory.EnumerateFiles(Path.GetDirectoryName(FixtureDll())!))
            File.Copy(file, Path.Combine(staged, Path.GetFileName(file)));
        var manifestPath = Path.Combine(staged, "reeve-plugin.json");
        await File.WriteAllTextAsync(manifestPath, ManifestText(ThisRelease()));
        (await DeclareCommand.RunAsync(["--manifest", manifestPath], NullLogger.Instance)).Should().Be(0);

        var (exitCode, stdout) = await RunValidateAsync(manifestPath, Path.Combine(staged, Fixture + ".dll"));

        exitCode.Should().Be(0, stdout);
        stdout.Should().Contain("\"status\":\"ok\"");
    }

    [Fact]
    public async Task A_manifest_that_requires_a_newer_release_is_refused_by_default()
    {
        var (exitCode, stdout) = await ValidateAsync("1.999.0");

        exitCode.Should().Be(3);
        stdout.Should().Contain("sdk_too_old").And.Contain("1.999.0");
    }

    [Theory]
    [InlineData("2.0.0")]
    [InlineData("0.9.0")]
    public async Task A_manifest_for_another_major_is_refused_as_a_mismatch(string floor)
    {
        var (exitCode, stdout) = await ValidateAsync(floor);

        exitCode.Should().Be(3);
        stdout.Should().Contain("sdk_major_mismatch");
    }

    [Fact]
    public async Task A_manifest_whose_floor_is_not_a_version_is_refused_rather_than_read_as_no_floor()
    {
        var (exitCode, stdout) = await ValidateAsync("latest");

        exitCode.Should().Be(3);
        stdout.Should().Contain("invalid_manifest").And.Contain("minSdkVersion");
    }

    [Fact]
    public async Task A_pre_split_manifest_with_only_minBackendVersion_is_refused_as_floor_missing()
    {
        var (exitCode, stdout) = await ValidateTextAsync(ManifestText("1.0.0").Replace("minSdkVersion", "minBackendVersion"));

        exitCode.Should().Be(3);
        stdout.Should().Contain("sdk_floor_missing").And.Contain("before the Reeve SDK split");
    }

    [Fact]
    public async Task A_manifest_with_no_floor_is_refused_as_floor_missing()
    {
        var (exitCode, stdout) = await ValidateTextAsync(ManifestText("1.0.0").Replace("\"minSdkVersion\": \"1.0.0\",", ""));

        exitCode.Should().Be(3);
        stdout.Should().Contain("sdk_floor_missing");
    }

    [Fact]
    public async Task A_manifest_with_only_a_compatibility_block_is_refused_as_floor_missing()
    {
        var (exitCode, stdout) = await ValidateTextAsync(ManifestText("1.0.0").Replace(
            "\"minSdkVersion\": \"1.0.0\",", "\"compatibility\": {\"minAppVersion\": \"1.0.0\"},"));

        exitCode.Should().Be(3);
        stdout.Should().Contain("sdk_floor_missing");
    }

    [Fact]
    public async Task A_manifest_with_both_floor_names_is_refused_as_invalid()
    {
        var (exitCode, stdout) = await ValidateTextAsync(
            ManifestText("1.0.0").Replace("\"minSdkVersion\": \"1.0.0\",", "\"minSdkVersion\": \"1.0.0\", \"minBackendVersion\": \"1.0.0\","));

        exitCode.Should().Be(3);
        stdout.Should().Contain("invalid_manifest").And.Contain("minBackendVersion");
    }

    [Fact]
    public async Task A_built_manifest_whose_floor_is_below_the_sdk_the_build_was_compiled_against_is_refused()
    {
        var staged = Path.Combine(dir, "bound");
        Directory.CreateDirectory(staged);
        foreach (var file in Directory.EnumerateFiles(Path.GetDirectoryName(FixtureDll())!))
            File.Copy(file, Path.Combine(staged, Path.GetFileName(file)));
        var manifestPath = Path.Combine(staged, "reeve-plugin.json");
        await File.WriteAllTextAsync(manifestPath, $$"""
            {"pluginTypeId":"observer-fixture","version":"1.0.0","displayName":"Observer Fixture","dllAssetName":"{{Fixture}}.dll",
             "builds":[{"targetFramework":"net{{Environment.Version.Major}}.0","sha256":"{{new string('a', 64)}}","minSdkVersion":"1.0.0"}]}
            """);

        var (exitCode, stdout) = await RunValidateAsync(manifestPath, Path.Combine(staged, Fixture + ".dll"));

        exitCode.Should().Be(3);
        stdout.Should().Contain("sdk_floor_below_build");
    }

    [Fact]
    public async Task A_malformed_deps_json_is_refused_with_its_own_code_naming_the_file()
    {
        var staged = Path.Combine(dir, "baddeps");
        Directory.CreateDirectory(staged);
        foreach (var file in Directory.EnumerateFiles(Path.GetDirectoryName(FixtureDll())!))
            File.Copy(file, Path.Combine(staged, Path.GetFileName(file)));
        await File.WriteAllTextAsync(Path.Combine(staged, Fixture + ".deps.json"), "{ nope");
        var manifestPath = Path.Combine(staged, "reeve-plugin.json");
        await File.WriteAllTextAsync(manifestPath, $$"""
            {"pluginTypeId":"observer-fixture","version":"1.0.0","displayName":"Observer Fixture","dllAssetName":"{{Fixture}}.dll",
             "builds":[{"targetFramework":"net{{Environment.Version.Major}}.0","sha256":"{{new string('a', 64)}}","minSdkVersion":"{{ThisRelease()}}"}]}
            """);

        var (exitCode, stdout) = await RunValidateAsync(manifestPath, Path.Combine(staged, Fixture + ".dll"));

        exitCode.Should().Be(3);
        stdout.Should().Contain("preflight_deps_unreadable").And.Contain(Fixture + ".deps.json");
    }

    [Fact]
    public async Task An_explicit_sdk_version_overrides_the_default()
    {
        var (exitCode, stdout) = await ValidateAsync(ThisRelease(), "--sdk-version", "1.0.0");

        exitCode.Should().Be(3);
        stdout.Should().Contain("sdk_too_old");
    }

    [Fact]
    public async Task An_explicit_sdk_version_that_is_not_a_version_is_refused()
    {
        var (exitCode, stdout) = await ValidateAsync("1.0.0", "--sdk-version", "latest");

        exitCode.Should().Be(3);
        stdout.Should().Contain("preflight_sdk_version_invalid");
    }

    [Fact]
    public async Task A_plugin_targeting_a_newer_runtime_is_reported_as_unsupported()
    {
        var dllPath = Path.Combine(dir, "FuturePlugin.dll");
        var builder = new PersistedAssemblyBuilder(new AssemblyName("FuturePlugin"), typeof(object).Assembly);
        var constructor = typeof(System.Runtime.Versioning.TargetFrameworkAttribute).GetConstructor([typeof(string)])!;
        builder.SetCustomAttribute(new CustomAttributeBuilder(constructor, [$".NETCoreApp,Version=v{Environment.Version.Major + 1}.0"]));
        builder.DefineDynamicModule("main");
        using (var stream = File.Create(dllPath)) builder.Save(stream);
        var manifestPath = Path.Combine(dir, "future-plugin.json");
        await File.WriteAllTextAsync(manifestPath, """
            {"pluginTypeId":"future","version":"1.0.0","displayName":"Future Plugin","dllAssetName":"FuturePlugin.dll","minSdkVersion":"1.4.0","sha256":"REPLACED_BY_CI"}
            """);

        using var loggerFactory = new NullLoggerFactory();
        var captured = new StringWriter();
        var previous = Console.Out;
        Console.SetOut(captured);
        try
        {
            var exitCode = await ValidateCommand.RunAsync(
                ["--manifest", manifestPath, "--dll", dllPath], NullLogger.Instance, loggerFactory, Environment.Version.Major);

            exitCode.Should().Be(3);
            captured.ToString().Should().Contain("target_framework_unsupported");
        }
        finally
        {
            Console.SetOut(previous);
        }
    }

    [Fact]
    public async Task A_dll_that_is_not_the_build_the_host_selects_is_refused_rather_than_graded_with_that_builds_floor()
    {
        var runtime = Environment.Version.Major;
        var dllPath = Path.Combine(dir, "FuturePlugin.dll");
        var builder = new PersistedAssemblyBuilder(new AssemblyName("FuturePlugin"), typeof(object).Assembly);
        var constructor = typeof(System.Runtime.Versioning.TargetFrameworkAttribute).GetConstructor([typeof(string)])!;
        builder.SetCustomAttribute(new CustomAttributeBuilder(constructor, [$".NETCoreApp,Version=v{runtime - 1}.0"]));
        builder.DefineDynamicModule("main");
        using (var stream = File.Create(dllPath)) builder.Save(stream);
        var hash = new string('a', 64);
        var manifestPath = Path.Combine(dir, "two-builds.json");
        await File.WriteAllTextAsync(manifestPath,
            $$"""{"pluginTypeId":"future","dllAssetName":"FuturePlugin.dll","builds":[{"targetFramework":"net{{runtime - 1}}.0","sha256":"{{hash}}","minSdkVersion":"1.4.0"},{"targetFramework":"net{{runtime}}.0","sha256":"{{hash}}","minSdkVersion":"1.4.0"}]}""");

        using var loggerFactory = new NullLoggerFactory();
        var captured = new StringWriter();
        var previous = Console.Out;
        Console.SetOut(captured);
        try
        {
            var exitCode = await ValidateCommand.RunAsync(
                ["--manifest", manifestPath, "--dll", dllPath], NullLogger.Instance, loggerFactory);

            exitCode.Should().Be(3);
            captured.ToString().Should().Contain("dll_is_not_the_selected_build");
        }
        finally
        {
            Console.SetOut(previous);
        }
    }

    [Fact]
    public async Task A_manifest_with_a_builds_list_is_refused_as_an_invalid_manifest()
    {
        var manifestPath = Path.Combine(dir, "builds-plugin.json");
        await File.WriteAllTextAsync(manifestPath, """
            {"pluginTypeId":"observer-fixture","builds":[{"runtime":"net10.0","dllAssetName":"PluginWithObserver.dll"}]}
            """);

        using var loggerFactory = new NullLoggerFactory();
        var captured = new StringWriter();
        var previous = Console.Out;
        Console.SetOut(captured);
        try
        {
            var exitCode = await ValidateCommand.RunAsync(
                ["--manifest", manifestPath, "--dll", FixtureDll()], NullLogger.Instance, loggerFactory);

            exitCode.Should().Be(3);
            captured.ToString().Should().Contain("invalid_manifest");
        }
        finally
        {
            Console.SetOut(previous);
        }
    }

    private async Task<(int ExitCode, string Stdout)> ValidateTextAsync(string manifestText, params string[] extra)
    {
        var manifestPath = Path.Combine(dir, "reeve-plugin.json");
        await File.WriteAllTextAsync(manifestPath, manifestText);
        return await RunValidateAsync(manifestPath, FixtureDll(), extra);
    }

    private async Task<(int ExitCode, string Stdout)> ValidateAsync(string minSdkVersion, params string[] extra)
    {
        var manifestPath = Path.Combine(dir, "reeve-plugin.json");
        await File.WriteAllTextAsync(manifestPath, ManifestText(minSdkVersion));
        return await RunValidateAsync(manifestPath, FixtureDll(), extra);
    }

    private static string ManifestText(string minSdkVersion) => $$"""
            {
              "pluginTypeId": "observer-fixture",
              "version": "1.0.0",
              "displayName": "Observer Fixture",
              "dllAssetName": "{{Fixture}}.dll",
              "minSdkVersion": "{{minSdkVersion}}",
              "sha256": "0000000000000000000000000000000000000000000000000000000000000000"
            }
            """;

    private static async Task<(int ExitCode, string Stdout)> RunValidateAsync(string manifestPath, string dll, params string[] extra)
    {
        using var loggerFactory = new NullLoggerFactory();
        var captured = new StringWriter();
        var previous = Console.Out;
        Console.SetOut(captured);
        try
        {
            var exitCode = await ValidateCommand.RunAsync(
                ["--manifest", manifestPath, "--dll", dll, .. extra], NullLogger.Instance, loggerFactory);
            return (exitCode, captured.ToString());
        }
        finally
        {
            Console.SetOut(previous);
        }
    }

    private static string FixtureDll()
    {
        var path = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,
            "..", "..", "..", "..", "..", "tests", "Fixtures", Fixture, "bin", BuildConfig, TestBuildOutput.FixtureTargetFramework, Fixture + ".dll"));
        File.Exists(path).Should().BeTrue($"the {Fixture} fixture must be built before this test runs");
        return path;
    }

    private const string BuildConfig =
#if DEBUG
        "Debug";
#else
        "Release";
#endif
}
