using AwesomeAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Reeve.PluginDev.Preflight;
using Reeve.PluginDev.TestSupport;
using Reeve.PluginPackaging;

namespace Reeve.PluginDev.Tests.Preflight;

public sealed class PluginPreflightFactoryCountTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "ReevePreflightFactories_" + Guid.NewGuid().ToString("N"));
    private readonly PluginPreflightValidator sut = new(NullLogger<PluginPreflightValidator>.Instance, Environment.Version.Major);

    public PluginPreflightFactoryCountTests() => Directory.CreateDirectory(root);

    public void Dispose()
    {
        try { Directory.Delete(root, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public async Task An_assembly_with_two_factories_is_refused_naming_how_many()
    {
        var dll = await WriteAsync("using Reeve.PluginAbstractions;\n" + Factory("First", "acme.first") + Factory("Second", "acme.second"));

        var result = await sut.ValidateAsync(dll, new PreflightManifest("acme.first", [], new SemVer(1, 0, 0)), "1.0.0", CancellationToken.None);

        var failure = result.Should().BeOfType<PreflightValidationResult.Failure>().Subject.Reason;
        failure.Code.Should().Be(PreflightValidationFailure.Codes.FactoryDuplicate);
        failure.Details.Should().ContainSingle().Which.Should().Contain("exports 2 IPluginFactory implementations; the host accepts exactly one.");
    }

    [Fact]
    public async Task An_assembly_with_one_factory_that_matches_the_manifest_passes()
    {
        var dll = await WriteAsync("using Reeve.PluginAbstractions;\n" + Factory("Only", "acme.only"));

        var result = await sut.ValidateAsync(dll, new PreflightManifest("acme.only", [], new SemVer(1, 0, 0)), "1.0.0", CancellationToken.None);

        result.Should().BeOfType<PreflightValidationResult.Success>();
    }

    [Fact]
    public async Task A_factory_whose_id_differs_from_the_manifest_is_refused_naming_both()
    {
        var dll = await WriteAsync("using Reeve.PluginAbstractions;\n" + Factory("Only", "acme.only"));

        var result = await sut.ValidateAsync(dll, new PreflightManifest("acme.other", [], new SemVer(1, 0, 0)), "1.0.0", CancellationToken.None);

        var failure = result.Should().BeOfType<PreflightValidationResult.Failure>().Subject.Reason;
        failure.Code.Should().Be(PreflightValidationFailure.Codes.TypeMismatch);
        failure.Details.Should().ContainSingle().Which.Should().Contain("declares PluginTypeId='acme.only'").And.Contain("pluginTypeId='acme.other'");
    }

    private async Task<string> WriteAsync(string source)
    {
        var path = Path.Combine(root, "Plugin.dll");
        await File.WriteAllBytesAsync(path, CompiledAssemblies.Compile("Plugin", source));
        return path;
    }

    private static string Factory(string name, string pluginTypeId) => $$"""
        public sealed class {{name}}Factory : IPluginFactory
        {
            public string PluginTypeId => "{{pluginTypeId}}";
            public string DisplayName => "{{name}}";
            public string Description => "{{name}}";
            public PluginCategory Category => PluginCategory.Input;
            public System.Collections.Generic.IReadOnlyCollection<PluginConfigField> ConfigurationSchema => [];
            public System.Collections.Generic.IReadOnlyList<Reeve.PluginAbstractions.Discovery.PluginDiscoveryMatcher> DiscoveryMatchers => [];
            public IReevePlugin Create(System.Guid instanceId, System.Collections.Generic.IReadOnlyDictionary<string, string> config, IPluginHostServices host)
                => throw new System.NotSupportedException();
        }

        """;
}
