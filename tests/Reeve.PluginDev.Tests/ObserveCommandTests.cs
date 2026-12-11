using AwesomeAssertions;
using Reeve.PluginDev.Observe;
using Reeve.PluginObservation;
using Reeve.PluginDev.TestSupport;

namespace Reeve.PluginDev.Tests;

[Collection("Console")]
public sealed class ObserveCommandTests : IDisposable
{
    private readonly ObserveReplayHarness replay = new();

    public void Dispose() => replay.Dispose();

    [Fact]
    public async Task A_plugin_without_a_checkpoint_source_is_a_usage_error()
    {
        var (exitCode, output) = await replay.ReplayAsync("PluginWithObserverNoCheckpoint",
            ObserveReplayHarness.Frames(("s1", 7)));

        exitCode.Should().Be(2, "2 is the tool's usage code");
        output.Should().Contain("IAdapterObservationCheckpointSource");
    }

    [Fact]
    public async Task A_file_whose_kinds_the_plugin_never_replicates_is_refused()
    {
        var mistyped = """{"kind":"sensorReadng","messageId":"m1","receivedAtMs":1726531200001,"payload":{"sensor":"s1","value":7}}"""
            + "\n";

        var (exitCode, output) = await replay.ReplayAsync("PluginWithObserver", mistyped);

        exitCode.Should().Be(2, "a run that replicated nothing certifies nothing, and a typo must not read as a pass");
        output.Should().Contain("sensorReadng").And.Contain("sensorReading");
        output.Should().NotContain("PASS");
    }

    [Theory]
    [InlineData("--redis", "127.0.0.1:6379")]
    [InlineData("--allow-shared-redis", "true")]
    [InlineData("--batch-interval-ms", "5")]
    [InlineData("--poll-ms", "20")]
    public async Task An_option_of_the_removed_transport_is_a_usage_error_naming_the_option(string option, string value)
    {
        var (exitCode, output) = await replay.ReplayAsync("PluginWithObserver", ObserveReplayHarness.Frames(("s1", 7)),
            option, value);

        exitCode.Should().Be(2, "silently ignoring it would let a run read as covering a transport it never touched");
        output.Should().Contain(option);
        output.Should().NotContain("PASS");
    }

    [Fact]
    public async Task A_plugin_that_is_not_there_is_a_usage_error()
    {
        var output = new StringWriter();
        var previous = Console.Error;
        Console.SetError(output);
        try
        {
            var framesPath = Path.Combine(Path.GetTempPath(), "ObserveMissingPlugin_" + Guid.NewGuid().ToString("N") + ".jsonl");
            await File.WriteAllTextAsync(framesPath, ObserveReplayHarness.Frames(("s1", 7)));
            try
            {
                var exitCode = await ObserveCommand.RunAsync(
                    ["replay", "--plugin", "/nonexistent/plugin.dll", "--frames", framesPath],
                    Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance);

                exitCode.Should().Be(2);
                output.ToString().Should().Contain("Plugin DLL not found");
            }
            finally
            {
                File.Delete(framesPath);
            }
        }
        finally
        {
            Console.SetError(previous);
        }
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-5")]
    [InlineData("90000")]
    public async Task A_timeout_the_replay_cannot_honour_is_a_usage_error(string seconds)
    {
        var (exitCode, output) = await replay.ReplayAsync("PluginWithObserver", ObserveReplayHarness.Frames(("s1", 7)),
            "--timeout-seconds", seconds);

        exitCode.Should().Be(2);
        output.Should().Contain("--timeout-seconds").And.NotContain("PASS");
    }
}
