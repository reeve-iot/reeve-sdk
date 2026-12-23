using Reeve.Contracts.Devices.Canonical;
using Reeve.PluginAbstractions;

namespace Reeve.PluginNative;

/// <summary>A request or an answer that carries nothing: <c>{}</c>.</summary>
public sealed record Empty
{
    /// <summary>The only value.</summary>
    public static Empty Value { get; } = new();
}

/// <summary>Fixed facts of the plugin, the JSON of <c>facts_json</c>.</summary>
public sealed record NativePluginFacts
{
    /// <summary>The type of the discovery provider, for a plugin that answers <c>discovery.scan</c>.</summary>
    public string? DiscoveryProviderType { get; init; }

    /// <summary>The kind of onboarding, for a plugin that answers <c>onboarding.context</c>.</summary>
    public string? OnboardingKind { get; init; }

    /// <summary>The name of the onboarding that people see.</summary>
    public string? OnboardingDisplayName { get; init; }

    /// <summary>Whether the plugin is an output. A plugin that answers <c>notification.send</c> always is.</summary>
    public bool IsOutput { get; init; }

    /// <summary>Whether other plugins can call this one, for a plugin that answers <c>peer.call</c>. With <c>false</c>
    /// <c>peers.list</c> does not name it and calls to it fail.</summary>
    public bool ExposesPeerCalls { get; init; } = true;

    /// <summary>The ids of the repair flows, for a plugin that answers <c>repair_flow.start</c>. The host answers for any other
    /// id itself.</summary>
    public IReadOnlyList<string>? RepairFlowIds { get; init; }
}

/// <summary>How an instance is doing.</summary>
/// <param name="Status">The state.</param>
/// <param name="Message">What people should know about it.</param>
/// <param name="CheckedAtUtc">When it was checked; now when left out.</param>
public sealed record HealthReport(PluginHealthStatus Status, string? Message = null, DateTimeOffset? CheckedAtUtc = null);

/// <summary>Whom a <c>reeve_host</c> stands for.</summary>
public enum HostScope
{
    /// <summary>A running instance.</summary>
    Instance,

    /// <summary>The plugin type without an instance.</summary>
    Type,

    /// <summary>One run of a block.</summary>
    Run,
}

/// <summary>Who the caller is and what it may use.</summary>
/// <param name="Scope">Whom the <c>reeve_host</c> stands for.</param>
/// <param name="ReplicaId">The replica of the backend that the plugin runs for.</param>
/// <param name="IsMultiReplica">Whether connections need an owner, see <c>connection.acquire</c>. The host says yes for any number
/// of replicas.</param>
/// <param name="GrantedPermissions">The permissions the plugin was given.</param>
/// <param name="AllDeviceTypes">Whether the device permissions cover every type of device.</param>
/// <param name="DeviceTypes">The types of devices they cover when not all.</param>
/// <param name="Services">The services that exist for the caller, see <see cref="NativeServices"/>.</param>
public sealed record HostInfo(
    HostScope Scope,
    string ReplicaId,
    bool IsMultiReplica,
    IReadOnlyList<string> GrantedPermissions,
    bool AllDeviceTypes,
    IReadOnlyList<DeviceType> DeviceTypes,
    IReadOnlyList<string> Services)
{
    /// <summary>The instance, for the scope of an instance.</summary>
    public Guid? InstanceId { get; init; }

    /// <summary>The run, for the scope of a run.</summary>
    public HostRun? Run { get; init; }
}

/// <summary>The workflow run a block belongs to.</summary>
/// <param name="ExecutionId">The run.</param>
/// <param name="OwnerUserId">The owner of the workflow; everything the block does is done with their rights.</param>
public sealed record HostRun(Guid ExecutionId, Guid OwnerUserId);

/// <summary>The services <c>host.info</c> can name.</summary>
public static class NativeServices
{
    /// <summary><c>devices.list</c>, <c>devices.get</c>, the metadata and the feeds.</summary>
    public const string DevicesRead = "devices.read";

    /// <summary><c>devices.command</c> and <c>devices.raw_properties</c>.</summary>
    public const string DevicesControl = "devices.control";

    /// <summary><c>devices.contribute_event</c>.</summary>
    public const string DevicesEvents = "devices.events";

    /// <summary><c>scenes.*</c>.</summary>
    public const string Scenes = "scenes";

    /// <summary><c>settings.*</c>.</summary>
    public const string Settings = "settings";

    /// <summary><c>oauth.tokens</c>.</summary>
    public const string OAuthTokens = "oauth.tokens";

    /// <summary><c>cache.*</c>.</summary>
    public const string Cache = "cache";

    /// <summary><c>storage.*</c>.</summary>
    public const string Storage = "storage";

    /// <summary><c>push.*</c>.</summary>
    public const string PushDevices = "push.devices";

    /// <summary><c>peers.*</c>.</summary>
    public const string Peers = "peers";

    /// <summary><c>egress.proxy</c>.</summary>
    public const string HttpEgress = "http.egress";

    /// <summary><c>tls.*</c>.</summary>
    public const string TlsTrust = "tls.trust";

    /// <summary><c>connection.*</c>.</summary>
    public const string ConnectionOwnership = "connection.ownership";

    /// <summary><c>script.*</c>.</summary>
    public const string Script = "script";
}
