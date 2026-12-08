using System.Reflection;
using System.Text.Json;
using Reeve.Adapters.Protocol;
using Reeve.Contracts;
using Reeve.PluginAbstractions;
using Reeve.PluginAbstractions.ObjectStorage;
using Reeve.PluginAbstractions.Repairs;

namespace Reeve.Plugins.ObserverFixture;

internal sealed partial class ObserverFixturePlugin
{
    private static readonly Type[] GatedFacades =
    [
        typeof(IDeviceReadAccess), typeof(IDeviceControlAccess), typeof(IDeviceEventContribution),
        typeof(ISceneControlAccess), typeof(ISettingsStoreAccess), typeof(IOAuthClientTokenAccess),
        typeof(IHttpEgress), typeof(IPluginDistributedCache),
        typeof(IObjectStorageAccess), typeof(IPeerPluginInvoke), typeof(IPushDeviceAccess),
        typeof(IWorkloadCommandSender), typeof(IWorkloadObservationView),
    ];

    private static readonly Dictionary<string, (string Member, Func<IPluginHostServices, Task> Call)> Effects = new(StringComparer.Ordinal)
    {
        ["audit"] = ("IPluginAuditSink.WriteAsync", h => h.AuditSink.WriteAsync("a", "b")),
        ["discovered"] = ("IDeviceEventSink.DeviceDiscoveredAsync",
            h => h.DeviceEvents.DeviceDiscoveredAsync(null!, default)),
        ["removed"] = ("IDeviceEventSink.DeviceRemovedAsync", h => h.DeviceEvents.DeviceRemovedAsync("d", default)),
        ["state-json"] = ("IDeviceEventSink.DeviceStateChangedAsync",
            h => h.DeviceEvents.DeviceStateChangedAsync("d", "{}", default)),
        ["state-canonical"] = ("IDeviceEventSink.DeviceStateChangedAsync",
            h => h.DeviceEvents.DeviceStateChangedAsync("d", null!, null, default)),
        ["capabilities"] = ("IDeviceEventSink.DeviceCapabilitiesChangedAsync",
            h => h.DeviceEvents.DeviceCapabilitiesChangedAsync("d", null!, default)),
        ["availability"] = ("IDeviceEventSink.DeviceAvailabilityChangedAsync",
            h => h.DeviceEvents.DeviceAvailabilityChangedAsync("d", true, default)),
        ["event"] = ("IDeviceEventSink.DeviceEventOccurredAsync",
            h => h.DeviceEvents.DeviceEventOccurredAsync("d", null!)),
        ["raise-issue"] = ("IPluginIssueRegistry.RaiseIssueAsync",
            h => h.IssueRegistry.RaiseIssueAsync("code", IssueSeverity.Warning, "message")),
        ["raise-issue-report"] = ("IPluginIssueRegistry.RaiseIssueAsync",
            h => h.IssueRegistry.RaiseIssueAsync(new IssueReport { Code = "code", Severity = IssueSeverity.Warning, Message = "message", Subject = "node" }, default)),
        ["clear-issue"] = ("IPluginIssueRegistry.ClearIssueAsync", h => h.IssueRegistry.ClearIssueAsync("code")),
        ["clear-issue-subject"] = ("IPluginIssueRegistry.ClearIssueAsync",
            h => h.IssueRegistry.ClearIssueAsync("code", "node", default)),
        ["metadata-set"] = ("IPluginDeviceMetadata.SetAsync",
            h => Get<IDeviceReadAccess>(h).DeviceMetadata.SetAsync(Guid.NewGuid(), null, default)),
        ["metadata-delete"] = ("IPluginDeviceMetadata.DeleteAsync",
            h => Get<IDeviceReadAccess>(h).DeviceMetadata.DeleteAsync(Guid.NewGuid(), default)),
        ["canonical-command"] = ("IDeviceControlAccess.SendCanonicalCommandAsync",
            h => Get<IDeviceControlAccess>(h).SendCanonicalCommandAsync(Guid.NewGuid(), null!, default)),
        ["raw-properties"] = ("IDeviceControlAccess.SetRawPropertiesAsync",
            h => Get<IDeviceControlAccess>(h).SetRawPropertiesAsync(Guid.NewGuid(), null!, default)),
        ["command-for-user"] = ("IDeviceControlAccess.SendCanonicalCommandForUserAsync",
            h => Get<IDeviceControlAccess>(h).SendCanonicalCommandForUserAsync(Guid.NewGuid(), Guid.NewGuid(), null!, default)),
        ["contribute-event"] = ("IDeviceEventContribution.ContributeEventAsync",
            h => Get<IDeviceEventContribution>(h).ContributeEventAsync(Guid.NewGuid(), null!, null, default)),
        ["activate-scene"] = ("ISceneService.ActivateSceneAsync",
            h => Get<ISceneControlAccess>(h).WithSceneServiceAsync((s, c) => s.ActivateSceneAsync(Guid.NewGuid(), c), default)),
        ["save-config"] = ("IIntegrationSettingsStore.SaveInstanceConfigAsync",
            h => Get<ISettingsStoreAccess>(h).WithSettingsStoreAsync(
                (s, c) => s.SaveInstanceConfigAsync(Guid.NewGuid(), new Dictionary<string, string>(), null, DateTimeOffset.UnixEpoch, c), default)),
        ["delete-config"] = ("IIntegrationSettingsStore.DeleteInstanceConfigAsync",
            h => Get<ISettingsStoreAccess>(h).WithSettingsStoreAsync(
                (s, c) => s.DeleteInstanceConfigAsync(Guid.NewGuid(), c), default)),
        ["save-value"] = ("IIntegrationSettingsStore.SaveValueAsync",
            h => Get<ISettingsStoreAccess>(h).WithSettingsStoreAsync(
                (s, c) => s.SaveValueAsync("k", "s", 1, DateTimeOffset.UnixEpoch, c), default)),
        ["http-client"] = ("IHttpEgress.CreateHttpClient", h => Sync(() => Get<IHttpEgress>(h).CreateHttpClient())),
        ["cache-set"] = ("IPluginDistributedCache.SetAsync",
            h => Get<IPluginDistributedCache>(h).SetAsync("k", "v", null, default)),
        ["cache-get-delete"] = ("IPluginDistributedCache.GetDeleteAsync",
            h => Get<IPluginDistributedCache>(h).GetDeleteAsync("k", default)),
        ["cache-try-set"] = ("IPluginDistributedCache.TrySetAsync",
            h => Get<IPluginDistributedCache>(h).TrySetAsync("k", "v", null, default)),
        ["cache-remove"] = ("IPluginDistributedCache.RemoveAsync",
            h => Get<IPluginDistributedCache>(h).RemoveAsync("k", default)),
        ["object-put-bytes"] = ("IObjectStorage.PutBytesAsync",
            h => Get<IObjectStorageAccess>(h).Storage.PutBytesAsync("k", default)),
        ["object-put-stream"] = ("IObjectStorage.PutStreamAsync",
            h => Get<IObjectStorageAccess>(h).Storage.PutStreamAsync("k", null!)),
        ["object-delete"] = ("IObjectStorage.DeleteAsync", h => Get<IObjectStorageAccess>(h).Storage.DeleteAsync("k")),
        ["peer-invoke"] = ("IPeerPluginInvoke.InvokeAsync", h => Get<IPeerPluginInvoke>(h).InvokeAsync("p", "{}")),
        ["push-delete"] = ("IPushDeviceAccess.DeletePushDeviceAsync",
            h => Get<IPushDeviceAccess>(h).DeletePushDeviceAsync(Guid.NewGuid(), default)),
        ["command-send"] = ("IWorkloadCommandSender.SendAdapterCommandAsync",
            h => Get<IWorkloadCommandSender>(h).SendAdapterCommandAsync("w", null!).AsTask()),
        ["command-await"] = ("IWorkloadCommandSender.SendAdapterCommandAndAwaitAsync",
            h => Get<IWorkloadCommandSender>(h).SendAdapterCommandAndAwaitAsync("w", null!, TimeSpan.FromSeconds(1))),
        ["checkpoint-hint"] = ("IWorkloadObservationView.RequestCheckpointAsync",
            h => Get<IWorkloadObservationView>(h).RequestCheckpointAsync(Guid.NewGuid()).AsTask()),
    };

    private bool _checkpointOverridden;
    private string? _checkpointOverride;

    private AdapterObservationCheckpoint? OverriddenCheckpoint() =>
        _checkpointOverride is null ? null : new AdapterObservationCheckpoint(_checkpointOverride, Complete: true);

    private Task IngestProbingAsync(string dataKind, string payloadJson) => RunProbeAsync(dataKind, payloadJson, owner: true);

    private ValueTask ObserveProbingAsync(AdapterObservation observation) =>
        new(RunProbeAsync(observation.FrameKind, observation.PayloadJson, owner: false));

    private async Task RunProbeAsync(string kind, string payloadJson, bool owner)
    {
        using var document = JsonDocument.Parse(payloadJson);
        var root = document.RootElement;
        var checkpointProperty = owner ? "ownerCheckpoint" : "followerCheckpoint";
        if (root.TryGetProperty(checkpointProperty, out var checkpoint))
        {
            _checkpointOverridden = true;
            _checkpointOverride = checkpoint.ValueKind == JsonValueKind.Null ? null : checkpoint.GetString();
        }

        if (root.TryGetProperty("probe", out var probe) && probe.GetString() is { } label)
        {
            await ProbeAsync(label, owner).ConfigureAwait(false);
        }

        if (string.Equals(kind, SensorKind, StringComparison.Ordinal)) Apply(kind, payloadJson);
    }

    private async Task ProbeAsync(string label, bool owner)
    {
        switch (label)
        {
            case "offered":
                foreach (var contract in GatedFacades)
                {
                    var facade = typeof(IPluginHostServices).GetMethod(nameof(IPluginHostServices.TryGet))!
                        .MakeGenericMethod(contract).Invoke(host, null);
                    if (facade is null) throw new InvalidOperationException($"{contract.Name} is not offered.");
                }
                break;
            case "ownership":
                var ownership = await Get<IWorkloadCommandSender>(host).GetSessionOwnershipAsync("w").ConfigureAwait(false);
                var expected = owner ? WorkloadSessionOwnership.Local : WorkloadSessionOwnership.Remote;
                if (ownership != expected) throw new InvalidOperationException($"Ownership is {ownership}, expected {expected}.");
                break;
            case "scopes":
                var ran = 0;
                await Get<ISceneControlAccess>(host).WithSceneServiceAsync((_, _) => { ran++; return Task.CompletedTask; }, default).ConfigureAwait(false);
                await Get<ISettingsStoreAccess>(host).WithSettingsStoreAsync((_, _) => { ran++; return Task.CompletedTask; }, default).ConfigureAwait(false);
                var answer = await Get<ISceneControlAccess>(host).WithSceneServiceAsync((_, _) => Task.FromResult(7), default).ConfigureAwait(false);
                if (ran != 2 || answer != 7) throw new InvalidOperationException($"A scope callback ran {ran} times and answered {answer}.");
                break;
            case "complete":
                AssertFacadeComplete(host.GetType());
                break;
            default:
                await Effects[label].Call(host).ConfigureAwait(false);
                break;
        }
    }

    private static void AssertFacadeComplete(Type facade)
    {
        var inherited = new List<string>();
        foreach (var type in new[] { facade }.Concat(facade.GetNestedTypes(BindingFlags.NonPublic | BindingFlags.Public)))
        {
            foreach (var contract in type.GetInterfaces().Where(i => i.Assembly.GetName().Name!.StartsWith("Reeve.", StringComparison.Ordinal)))
            {
                var map = type.GetInterfaceMap(contract);
                for (var i = 0; i < map.InterfaceMethods.Length; i++)
                {
                    if (map.TargetMethods[i].DeclaringType != type) inherited.Add($"{contract.Name}.{map.InterfaceMethods[i].Name}");
                }
            }
        }

        if (inherited.Count > 0) throw new InvalidOperationException($"Left to an interface default: {string.Join(", ", inherited)}.");
    }

    private static T Get<T>(IPluginHostServices host) where T : class =>
        host.TryGet<T>() ?? throw new InvalidOperationException($"{typeof(T).Name} is not offered by the facade.");

    private static Task Sync(Action call)
    {
        call();
        return Task.CompletedTask;
    }
}
