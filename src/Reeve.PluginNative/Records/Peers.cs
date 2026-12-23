using Reeve.Contracts.Devices.Canonical;
using Reeve.PluginAbstractions;

namespace Reeve.PluginNative;

/// <summary>A call of another plugin.</summary>
/// <param name="CallerPluginTypeId">The plugin that calls.</param>
/// <param name="CallerInstanceId">Its instance.</param>
/// <param name="Payload">What it asks, in words the two plugins agree on.</param>
public sealed record PeerCallRequest(string CallerPluginTypeId, Guid CallerInstanceId, string Payload);

/// <summary>Calls another plugin.</summary>
/// <param name="PluginTypeId">The plugin to call.</param>
/// <param name="Payload">What to ask, in words the two plugins agree on.</param>
/// <param name="InstanceId">Its instance; needed when several take calls.</param>
public sealed record PeerInvokeRequest(string PluginTypeId, string Payload, Guid? InstanceId = null);

/// <summary>The answer of a plugin to another.</summary>
/// <param name="Result">The answer, in words the two plugins agree on.</param>
public sealed record PeerResponse(string Result);

/// <summary>The plugin instances that take calls, without the caller.</summary>
/// <param name="Peers">The instances.</param>
public sealed record PeersListResponse(IReadOnlyList<PeerPluginRef> Peers);

/// <summary>The state that the next process of the instance takes over.</summary>
/// <param name="State">The state; left out when there is none.</param>
public sealed record DrainCaptureResponse(byte[]? State = null);

/// <summary>The state of the previous process of the instance.</summary>
/// <param name="State">What <c>drain.capture</c> gave.</param>
public sealed record DrainRestoreRequest(byte[] State);

/// <summary>What the host needs to refresh the instance's OAuth tokens.</summary>
/// <param name="Context">The endpoint and the client; left out when the host does not refresh them.</param>
public sealed record OAuthRefreshContextResponse(OAuthRefreshContext? Context = null);

/// <summary>The current OAuth tokens of an instance.</summary>
/// <param name="Tokens">The tokens; left out when it has none.</param>
public sealed record OAuthTokensResponse(OAuthClientTokenSet? Tokens = null);

/// <summary>Names a plugin instance.</summary>
/// <param name="InstanceId">The instance.</param>
public sealed record InstanceIdRequest(Guid InstanceId);

/// <summary>Names a user.</summary>
/// <param name="UserId">The user.</param>
public sealed record UserIdRequest(Guid UserId);

/// <summary>The running output instances of this plugin, those of other pool replicas included.</summary>
/// <param name="Outputs">The instances.</param>
public sealed record NotifyOutputsResponse(IReadOnlyList<NotifyOutput> Outputs);

/// <summary>An output instance.</summary>
/// <param name="InstanceId">The instance.</param>
/// <param name="TakesNotifications">Whether <c>notify.send</c> and <c>notify.test</c> can use it.</param>
/// <param name="Health">How it is doing.</param>
public sealed record NotifyOutput(Guid InstanceId, bool TakesNotifications, HealthReport Health);

/// <summary>A notification for an output instance of this plugin.</summary>
/// <param name="InstanceId">The instance.</param>
/// <param name="Title">Its title.</param>
/// <param name="Message">Its text.</param>
/// <param name="Level">How urgent it is.</param>
/// <param name="UserId">Whom it is for; when left out, channels that need a user do not apply.</param>
public sealed record NotifySendRequest(
    Guid InstanceId, string Title, string Message, string? Level = null, Guid? UserId = null);

/// <summary>The push devices of a user.</summary>
/// <param name="Devices">The devices.</param>
public sealed record PushListResponse(IReadOnlyList<PushDeviceInfo> Devices);

/// <summary>Deletes a push device.</summary>
/// <param name="PushDeviceId">The device, as <c>push.list</c> named it.</param>
public sealed record PushDeleteRequest(Guid PushDeviceId);

/// <summary>Names a connection that only one replica may hold.</summary>
/// <param name="ResourceId">The connection, in the plugin's own words.</param>
public sealed record ConnectionResourceRequest(string ResourceId);

/// <summary>Whether this instance holds the connection.</summary>
/// <param name="Held">Whether it does. <c>connection.acquire</c> also says no when the instance held it before the call; no
/// means "not now", so try again after a while.</param>
public sealed record ConnectionHeldResponse(bool Held);

/// <summary>A device command for the replica that holds the connection: <see cref="Command"/>, or
/// <see cref="CommandName"/> with <see cref="PayloadJson"/>.</summary>
/// <param name="ResourceId">The connection.</param>
/// <param name="SourceId">The id the plugin gave the device.</param>
public sealed record ConnectionCommandRequest(string ResourceId, string SourceId)
{
    /// <summary>A typed command; arrives as <c>input.command</c>.</summary>
    public DeviceCommand? Command { get; init; }

    /// <summary>The name of a vendor command; arrives as <c>input.command_raw</c>.</summary>
    public string? CommandName { get; init; }

    /// <summary>The payload of the vendor command, a JSON text.</summary>
    public string? PayloadJson { get; init; }
}
