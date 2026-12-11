using AwesomeAssertions;
using Reeve.PluginDev;

namespace Reeve.PluginDev.Tests;

[Collection("Console")]
public sealed class DeployRenderOutputTests : IDisposable
{
    private static readonly string Bluetooth = Path.Combine(AppContext.BaseDirectory, "fixtures", "deployment-bluetooth.json");
    private readonly string root = Path.Combine(Path.GetTempPath(), "ReeveDeployRenderOutput_" + Guid.NewGuid().ToString("N"));

    public DeployRenderOutputTests() => Directory.CreateDirectory(root);

    public void Dispose()
    {
        try { Directory.Delete(root, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public async Task A_render_without_a_manifest_is_a_usage_error()
    {
        var (exit, _, error) = await RunAsync("render", "--provider", "kubernetes");

        exit.Should().Be(2);
        error.Should().Contain("Missing manifest. Usage: reeve-plugindev deploy render <manifest>");
    }

    [Fact]
    public async Task A_render_for_a_provider_that_is_not_one_of_the_known_ones_is_a_usage_error()
    {
        var (exit, output, error) = await RunAsync("render", Bluetooth, "--provider", "nomad");

        exit.Should().Be(2);
        output.Should().BeEmpty();
        error.Should().Contain("Unknown --provider 'nomad'. Expected one of: kubernetes, compose, manual.");
    }

    [Fact]
    public async Task A_render_of_a_manifest_file_that_does_not_exist_fails_with_exit_1()
    {
        var (exit, output, error) = await RunAsync("render", Path.Combine(root, "absent.json"), "--provider", "compose");

        exit.Should().Be(1);
        output.Should().BeEmpty();
        error.Should().StartWith("FAIL:");
    }

    [Theory]
    [InlineData("{not json", "FAIL: --params is not valid JSON")]
    [InlineData("[1, 2]", "FAIL: --params must be a JSON object of name")]
    public async Task Params_that_are_not_a_json_object_fail_the_render_before_anything_is_printed(string parameters, string expected)
    {
        var (exit, output, error) = await RunAsync("render", Bluetooth, "--provider", "compose", "--params", parameters);

        exit.Should().Be(1);
        output.Should().BeEmpty();
        error.Should().Contain(expected);
    }

    [Fact]
    public async Task A_render_without_out_prints_the_header_then_each_workload_then_its_notes()
    {
        var (exit, output, _) = await RunAsync("render", Bluetooth, "--provider", "kubernetes");

        exit.Should().Be(0);
        output.Should().MatchRegex(
            @"(?s)\ARendering 1 workload\(s\) as provider 'kubernetes' \(kubernetes\)\.\r?\n  gateway-url: wss://\S+\r?\n  token:       external-secret mode \(no token emitted\)\r?\n\r?\n"
            + @"# ---- workload 'ble-adapter' \(kubernetes\) ----\r?\n.*kind: Deployment.*\r?\n\r?\n# notes:\r?\n#   - .*\r?\n\r?\n\z");
    }

    [Fact]
    public async Task A_render_that_reveals_the_token_says_it_is_a_placeholder()
    {
        var (exit, output, _) = await RunAsync("render", Bluetooth, "--provider", "compose", "--reveal-token");

        exit.Should().Be(0);
        output.Should().Contain($"  token:       {DeployCommand.PlaceholderToken} (author placeholder — NOT a real token)")
            .And.NotContain("external-secret mode");
    }

    [Fact]
    public async Task A_render_to_a_directory_names_each_file_it_wrote_instead_of_printing_the_artifact()
    {
        var outDir = Path.Combine(root, "artifacts");

        var (exit, output, _) = await RunAsync("render", Bluetooth, "--provider", "compose", "--out", outDir);

        exit.Should().Be(0);
        var written = Path.Combine(outDir, "ble-adapter.compose.yaml");
        File.Exists(written).Should().BeTrue();
        output.Should().Contain("# ---- workload 'ble-adapter' (compose) ----")
            .And.Contain($"  wrote {written}")
            .And.NotContain("services:")
            .And.Contain("# notes:");
    }

    [Fact]
    public async Task The_gateway_url_and_plugin_type_id_given_on_the_command_line_reach_the_render()
    {
        var (exit, output, _) = await RunAsync("render", Bluetooth, "--provider", "env", "--gateway-url", "wss://gateway.test/gw", "--plugin-type-id", "acme.frobnicator");

        exit.Should().Be(0);
        output.Should().Contain("  gateway-url: wss://gateway.test/gw").And.Contain("REEVE_GATEWAY_URL=wss://gateway.test/gw")
            .And.Contain("reeve-wl-acme-frobnicator-");
    }

    private static async Task<(int ExitCode, string Output, string Error)> RunAsync(params string[] args)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var previousOutput = Console.Out;
        var previousError = Console.Error;
        Console.SetOut(output);
        Console.SetError(error);
        try
        {
            var exitCode = await DeployCommand.RunAsync(args, Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance);
            return (exitCode, output.ToString(), error.ToString());
        }
        finally
        {
            Console.SetOut(previousOutput);
            Console.SetError(previousError);
        }
    }
}
