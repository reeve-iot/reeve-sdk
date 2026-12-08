using System.Text.Json.Nodes;
using AwesomeAssertions;
using Microsoft.Extensions.Logging;
using Reeve.PluginDev.TestSupport;
using Reeve.PluginObservation;

namespace Reeve.PluginDev.Tests;

internal sealed class RecordingLogger : ILogger
{
    private readonly List<string> messages = [];

    public string Text
    {
        get
        {
            lock (messages) return string.Join(Environment.NewLine, messages);
        }
    }

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        lock (messages) messages.Add($"{logLevel}: {formatter(state, exception)} {exception?.Message}");
    }
}

internal static class ProbeReplay
{
    public const string Fixture = "PluginWithObserverProbing";

    public static ReplayFrame Frame(string? probe = null, string? ownerCheckpoint = null, string? followerCheckpoint = null,
        bool nullOwnerCheckpoint = false, bool nullFollowerCheckpoint = false)
    {
        var payload = new JsonObject { ["sensor"] = "probe", ["value"] = 1 };
        if (probe is not null) payload["probe"] = probe;
        if (ownerCheckpoint is not null || nullOwnerCheckpoint) payload["ownerCheckpoint"] = ownerCheckpoint;
        if (followerCheckpoint is not null || nullFollowerCheckpoint) payload["followerCheckpoint"] = followerCheckpoint;
        return new ReplayFrame("sensorReading", "m1", 1_726_531_200_001L, payload.ToJsonString());
    }

    public static Task<ObservationReplayReport> RunAsync(ReplayFrame frame, RecordingLogger logger, string fixture = Fixture) =>
        ObserveReplayHarness.ReportAsync(fixture, [frame], logger);
}

public sealed class ObserveFacadeReplayTests
{
    public static TheoryData<string> EffectLabels => [.. Effects.Select(e => e.Label)];

    public static TheoryData<string> OfferedChecks => ["offered", "ownership", "scopes", "complete"];

    private static readonly (string Label, string Member)[] Effects =
    [
        ("audit", "IPluginAuditSink.WriteAsync"),
        ("discovered", "IDeviceEventSink.DeviceDiscoveredAsync"),
        ("removed", "IDeviceEventSink.DeviceRemovedAsync"),
        ("state-json", "IDeviceEventSink.DeviceStateChangedAsync"),
        ("state-canonical", "IDeviceEventSink.DeviceStateChangedAsync"),
        ("capabilities", "IDeviceEventSink.DeviceCapabilitiesChangedAsync"),
        ("availability", "IDeviceEventSink.DeviceAvailabilityChangedAsync"),
        ("event", "IDeviceEventSink.DeviceEventOccurredAsync"),
        ("raise-issue", "IPluginIssueRegistry.RaiseIssueAsync"),
        ("raise-issue-report", "IPluginIssueRegistry.RaiseIssueAsync"),
        ("clear-issue", "IPluginIssueRegistry.ClearIssueAsync"),
        ("clear-issue-subject", "IPluginIssueRegistry.ClearIssueAsync"),
        ("metadata-set", "IPluginDeviceMetadata.SetAsync"),
        ("metadata-delete", "IPluginDeviceMetadata.DeleteAsync"),
        ("canonical-command", "IDeviceControlAccess.SendCanonicalCommandAsync"),
        ("raw-properties", "IDeviceControlAccess.SetRawPropertiesAsync"),
        ("command-for-user", "IDeviceControlAccess.SendCanonicalCommandForUserAsync"),
        ("contribute-event", "IDeviceEventContribution.ContributeEventAsync"),
        ("activate-scene", "ISceneService.ActivateSceneAsync"),
        ("save-config", "IIntegrationSettingsStore.SaveInstanceConfigAsync"),
        ("delete-config", "IIntegrationSettingsStore.DeleteInstanceConfigAsync"),
        ("save-value", "IIntegrationSettingsStore.SaveValueAsync"),
        ("http-client", "IHttpEgress.CreateHttpClient"),
        ("cache-set", "IPluginDistributedCache.SetAsync"),
        ("cache-get-delete", "IPluginDistributedCache.GetDeleteAsync"),
        ("cache-try-set", "IPluginDistributedCache.TrySetAsync"),
        ("cache-remove", "IPluginDistributedCache.RemoveAsync"),
        ("object-put-bytes", "IObjectStorage.PutBytesAsync"),
        ("object-put-stream", "IObjectStorage.PutStreamAsync"),
        ("object-delete", "IObjectStorage.DeleteAsync"),
        ("peer-invoke", "IPeerPluginInvoke.InvokeAsync"),
        ("push-delete", "IPushDeviceAccess.DeletePushDeviceAsync"),
        ("command-send", "IWorkloadCommandSender.SendAdapterCommandAsync"),
        ("command-await", "IWorkloadCommandSender.SendAdapterCommandAndAwaitAsync"),
        ("checkpoint-hint", "IWorkloadObservationView.RequestCheckpointAsync"),
    ];

    [Theory]
    [MemberData(nameof(EffectLabels))]
    public async Task Every_effect_causing_member_is_recorded_and_refused_on_the_follower_and_allowed_on_the_owner(string label)
    {
        var logger = new RecordingLogger();

        var report = await ProbeReplay.RunAsync(ProbeReplay.Frame(probe: label), logger);

        report.FollowerEffect.Should().Be(Effects.Single(e => e.Label == label).Member,
            "the record is taken on the facade side, before the refusal is thrown");
        report.ObservationsFailed.Should().Be(1, "the follower's call was refused, so its observer threw");
        report.ObservationsDelivered.Should().Be(0, "a frame the observer threw on is not counted as applied");
        report.Replicated.Should().BeFalse();
        report.CheckpointProblem.Should().BeNull("the owner's call was allowed, so its ingestor went on to apply the frame");
        report.Difference.Should().NotBeNull().And.Subject.As<JsonDifference>().Path.Should().Be("$.applied", logger.Text);
    }

    [Theory]
    [MemberData(nameof(OfferedChecks))]
    public async Task Both_copies_get_the_whole_facade_and_the_recorder_leaves_no_member_to_an_interface_default(string check)
    {
        var logger = new RecordingLogger();

        var report = await ProbeReplay.RunAsync(ProbeReplay.Frame(probe: check), logger);

        report.Passed.Should().BeTrue(logger.Text);
        report.ObservationsFailed.Should().Be(0);
        report.ObservationsDelivered.Should().Be(report.FramesReplicated);
        report.FollowerEffect.Should().BeNull();
    }
}

public sealed class ObserveCheckpointReplayTests
{
    private const string Before = """{"applied":0,"sensors":{}}""";
    private const string After = """{"applied":1,"sensors":{"s1":7}}""";

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("{ not json")]
    public async Task An_owner_with_nothing_to_compare_is_refused(string? owner)
    {
        var report = await ProbeReplay.RunAsync(
            ProbeReplay.Frame(ownerCheckpoint: owner, followerCheckpoint: After, nullOwnerCheckpoint: owner is null), new RecordingLogger());

        report.CheckpointProblem.Should().NotBeNull().And.Subject.As<string>().Should().Contain("owner");
        report.Passed.Should().BeFalse();
    }

    [Fact]
    public async Task A_plugin_with_no_checkpoint_before_its_first_frame_passes_once_it_publishes_state()
    {
        var report = await ProbeReplay.RunAsync(ProbeReplay.Frame(), new RecordingLogger(), "PluginWithObserverLazyCheckpoint");

        report.CheckpointProblem.Should().BeNull("a missing baseline is not the same as an unchanged one");
        report.Difference.Should().BeNull();
        report.Passed.Should().BeTrue();
    }

    [Fact]
    public async Task An_owner_checkpoint_that_did_not_move_is_refused()
    {
        var report = await ProbeReplay.RunAsync(
            ProbeReplay.Frame(ownerCheckpoint: Before, followerCheckpoint: Before), new RecordingLogger());

        report.CheckpointProblem.Should().Contain("same before and after");
        report.Passed.Should().BeFalse();
    }

    [Fact]
    public async Task Formatting_alone_does_not_count_as_the_owner_moving()
    {
        var report = await ProbeReplay.RunAsync(
            ProbeReplay.Frame(ownerCheckpoint: """{ "sensors": {}, "applied": 0 }""", followerCheckpoint: After),
            new RecordingLogger());

        report.CheckpointProblem.Should().Contain("same before and after");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("null")]
    [InlineData("{}")]
    public async Task A_follower_with_no_state_is_a_failure_rather_than_a_match(string? follower)
    {
        var report = await ProbeReplay.RunAsync(
            ProbeReplay.Frame(ownerCheckpoint: After, followerCheckpoint: follower, nullFollowerCheckpoint: follower is null),
            new RecordingLogger());

        report.CheckpointProblem.Should().Contain("follower");
        report.Passed.Should().BeFalse();
    }

    [Fact]
    public async Task An_owner_that_moved_and_a_follower_that_has_state_is_left_to_the_differ()
    {
        var report = await ProbeReplay.RunAsync(
            ProbeReplay.Frame(ownerCheckpoint: After, followerCheckpoint: After), new RecordingLogger());

        report.CheckpointProblem.Should().BeNull();
        report.Difference.Should().BeNull();
        report.Passed.Should().BeTrue();
    }

    [Fact]
    public async Task Property_order_and_whitespace_do_not_count_as_a_difference()
    {
        var follower = """
            {
              "sensors": { "s2": 3, "s1": 9 },
              "applied": 2
            }
            """;

        var report = await ProbeReplay.RunAsync(
            ProbeReplay.Frame(ownerCheckpoint: """{"applied":2,"sensors":{"s1":9,"s2":3}}""", followerCheckpoint: follower),
            new RecordingLogger());

        report.Difference.Should().BeNull();
        report.Passed.Should().BeTrue();
    }

    [Theory]
    [InlineData("""{"applied":2,"sensors":{"s1":9}}""", """{"applied":2,"sensors":{"s1":90}}""", "$.sensors.s1")]
    [InlineData("""{"applied":2,"sensors":{"s1":9}}""", """{"applied":3,"sensors":{"s1":9}}""", "$.applied")]
    [InlineData("""{"sensors":{"s1":9}}""", """{"sensors":{}}""", "$.sensors.s1")]
    [InlineData("""{"rows":[1,2]}""", """{"rows":[1,3]}""", "$.rows[1]")]
    public async Task The_first_differing_path_is_reported(string owner, string follower, string expected)
    {
        var report = await ProbeReplay.RunAsync(
            ProbeReplay.Frame(ownerCheckpoint: owner, followerCheckpoint: follower), new RecordingLogger());

        report.Difference.Should().NotBeNull().And.Subject.As<JsonDifference>().Path.Should().Be(expected);
        report.Passed.Should().BeFalse();
    }
}
