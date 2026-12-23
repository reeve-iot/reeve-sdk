using System.Text.Json.Nodes;
using AwesomeAssertions;
using Reeve.PluginDev.TestSupport;

namespace Reeve.PluginDev.Tests;

[Collection("Console")]
public sealed class NativePluginCommandTests
{
    private readonly NativePluginSource plugin = new();

    private static async Task<(int ExitCode, string Error)> RunAsync(params string[] arguments)
    {
        var previous = (Console.Out, Console.Error);
        var error = new StringWriter();
        Console.SetOut(TextWriter.Null);
        Console.SetError(error);
        try { return (await Program.Main(arguments), error.ToString()); }
        finally
        {
            Console.SetOut(previous.Out);
            Console.SetError(previous.Error);
        }
    }

    [Theory]
    [InlineData("validate")]
    [InlineData("render")]
    public async Task Deploy_says_that_a_native_plugin_has_no_workloads(string verb)
    {
        plugin.Edit(manifest => manifest["deployment"] = new JsonObject());

        var result = await RunAsync("deploy", verb, plugin.ManifestPath, "--provider", "compose");

        result.ExitCode.Should().Be(1);
        result.Error.Should().Contain("cannot deploy workloads");
    }

    [Fact]
    public async Task Declare_leaves_the_declaration_to_the_author()
    {
        var before = await File.ReadAllTextAsync(plugin.ManifestPath);

        var result = await RunAsync("declare", "--manifest", plugin.ManifestPath);

        result.ExitCode.Should().Be(1);
        result.Error.Should().Contain("written by its author");
        (await File.ReadAllTextAsync(plugin.ManifestPath)).Should().Be(before);
    }

    [Fact]
    public async Task Test_names_the_build_tool_of_the_plugin_when_it_knows_none()
    {
        var result = await RunAsync("test", "--project", plugin.Root);

        result.ExitCode.Should().Be(2);
        result.Error.Should().Contain("its own build tool");
    }

    [Fact]
    public async Task Test_runs_the_tests_of_a_rust_plugin()
    {
        Directory.CreateDirectory(Path.Combine(plugin.Root, "src"));
        await File.WriteAllTextAsync(Path.Combine(plugin.Root, "Cargo.toml"), "[package]\nname = \"acme\"\nversion = \"1.0.0\"\nedition = \"2021\"\n");
        var source = Path.Combine(plugin.Root, "src", "lib.rs");

        await File.WriteAllTextAsync(source, "#[test] fn holds() {}\n");
        (await RunAsync("test", "--project", plugin.Root)).ExitCode.Should().Be(0);

        await File.WriteAllTextAsync(source, "#[test] fn fails() { panic!(); }\n");
        (await RunAsync("test", "--project", plugin.Root)).ExitCode.Should().NotBe(0);
    }
}
