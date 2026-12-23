using System.Text.Json;
using Reeve.Contracts;
using Reeve.Contracts.Devices;
using Reeve.Contracts.Devices.Canonical;
using Reeve.PluginAbstractions;

namespace Reeve.PluginNative;

/// <summary>Names a device of the home.</summary>
/// <param name="DeviceId">The device.</param>
public sealed record DeviceIdRequest(Guid DeviceId);

/// <summary>Names several devices of the home.</summary>
/// <param name="DeviceIds">The devices.</param>
public sealed record DeviceIdsRequest(IReadOnlyList<Guid> DeviceIds);

/// <summary>Names several devices and the user who asks.</summary>
/// <param name="UserId">The user.</param>
/// <param name="DeviceIds">The devices.</param>
public sealed record DevicesGetForUserRequest(Guid UserId, IReadOnlyList<Guid> DeviceIds);

/// <summary>Devices in short.</summary>
/// <param name="Devices">The devices.</param>
public sealed record DeviceListResponse(IReadOnlyList<DeviceSummary> Devices);

/// <summary>Devices in detail.</summary>
/// <param name="Devices">The devices.</param>
public sealed record DeviceDetailsResponse(IReadOnlyList<DeviceDetail> Devices);

/// <summary>A device in detail.</summary>
/// <param name="Device">The device; left out when there is none the plugin may see.</param>
public sealed record DeviceGetResponse(DeviceDetail? Device = null);

/// <summary>A command to a device.</summary>
/// <param name="DeviceId">The device.</param>
/// <param name="Command">The values to set.</param>
public sealed record DeviceCommandRequest(Guid DeviceId, CanonicalDeviceCommandRequest Command);

/// <summary>A command to a device with the rights of a user.</summary>
/// <param name="UserId">The user.</param>
/// <param name="DeviceId">The device.</param>
/// <param name="Command">The values to set.</param>
public sealed record DeviceCommandForUserRequest(Guid UserId, Guid DeviceId, CanonicalDeviceCommandRequest Command);

/// <summary>Vendor properties to write.</summary>
/// <param name="DeviceId">The device.</param>
/// <param name="Properties">The values by vendor key.</param>
public sealed record DeviceRawPropertiesRequest(Guid DeviceId, IReadOnlyDictionary<string, JsonElement> Properties);

/// <summary>An event for a device of another plugin.</summary>
/// <param name="DeviceId">The device.</param>
/// <param name="Event">The event; its own <c>deviceId</c> is left out.</param>
/// <param name="ObservedAtUtc">When the plugin saw it, if that differs from when it occurred.</param>
public sealed record DeviceContributeEventRequest(
    Guid DeviceId, DeviceEventOccurredEvent Event, DateTimeOffset? ObservedAtUtc = null);

/// <summary>Whether the host took the event.</summary>
/// <param name="Accepted">Whether it did.</param>
public sealed record DeviceContributeEventResponse(bool Accepted);

/// <summary>The metadata of a device.</summary>
/// <param name="Metadata">The JSON document; left out when there is none.</param>
public sealed record DeviceMetadataResponse(JsonElement? Metadata = null);

/// <summary>Replaces the metadata of a device.</summary>
/// <param name="DeviceId">The device.</param>
/// <param name="Metadata">The document; clears what plugins stored when left out. The keys of the owner, <c>isExposed</c> and those
/// that begin with <c>matterBridge</c>, stay and cannot be written.</param>
public sealed record DeviceMetadataSetRequest(Guid DeviceId, JsonElement? Metadata = null);

/// <summary>The metadata of all devices the plugin may see.</summary>
/// <param name="Metadata">The JSON documents by device; <c>null</c> for an empty entry.</param>
public sealed record DeviceMetadataAllResponse(IReadOnlyDictionary<Guid, JsonElement?> Metadata);

/// <summary>A feed of device states.</summary>
public enum FeedKind
{
    /// <summary>States as the host stores them, in <see cref="FeedEventRequest.State"/>.</summary>
    State,

    /// <summary>States by canonical property, in <see cref="FeedEventRequest.Typed"/>.</summary>
    Typed,
}

/// <summary>Names a feed.</summary>
/// <param name="Feed">The feed.</param>
public sealed record FeedRequest(FeedKind Feed);

/// <summary>A device state of a feed; exactly one member is there.</summary>
public sealed record FeedEventRequest
{
    /// <summary>The state, from the feed <see cref="FeedKind.State"/>.</summary>
    public DeviceStateSnapshot? State { get; init; }

    /// <summary>The state, from the feed <see cref="FeedKind.Typed"/>.</summary>
    public TypedDeviceSnapshot? Typed { get; init; }
}
