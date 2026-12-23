using Reeve.Contracts;
using Reeve.Contracts.Devices.Canonical;
using Reeve.PluginAbstractions;

namespace Reeve.PluginNative;

/// <summary>A device with everything it can do.</summary>
/// <param name="Device">The device; <c>deviceKind</c> says which record it is.</param>
public sealed record DeviceDiscoveredRequest(TypedDiscoveredDevice Device);

/// <summary>A device that is gone for good.</summary>
/// <param name="SourceId">The id the plugin gave the device.</param>
public sealed record DeviceRemovedRequest(string SourceId);

/// <summary>The state of a device: <see cref="State"/>, or <see cref="RawPayload"/> alone when the plugin cannot
/// express it in the canonical model.</summary>
/// <param name="SourceId">The id the plugin gave the device.</param>
public sealed record DeviceStateRequest(string SourceId)
{
    /// <summary>The canonical state; its <c>type</c> says which record it is.</summary>
    public CanonicalDevice? State { get; init; }

    /// <summary>The state keys that this report carries. The others keep the value they had. Without the list, the report
    /// carries all that are not null.</summary>
    public IReadOnlyList<string>? ReportedKeys { get; init; }

    /// <summary>What the vendor sent, as text.</summary>
    public string? RawPayload { get; init; }
}

/// <summary>What a device can do now.</summary>
/// <param name="SourceId">The id the plugin gave the device.</param>
/// <param name="Descriptor">Its capabilities.</param>
public sealed record DeviceCapabilitiesRequest(string SourceId, CapabilityAvailabilityDescriptor Descriptor);

/// <summary>Whether a device is reachable.</summary>
/// <param name="SourceId">The id the plugin gave the device.</param>
/// <param name="Online">Whether it is.</param>
public sealed record DeviceAvailabilityRequest(string SourceId, bool Online);

/// <summary>A momentary event of a device.</summary>
/// <param name="SourceId">The id the plugin gave the device.</param>
/// <param name="Event">The event; its <c>deviceId</c> is left out, the host knows the device by its source id.</param>
/// <param name="RawPayload">What the vendor sent, as text.</param>
/// <param name="ObservedAtUtc">When the plugin saw it, if that differs from when it occurred.</param>
public sealed record DeviceEventRequest(
    string SourceId, DeviceEventOccurredEvent Event, string? RawPayload = null, DateTimeOffset? ObservedAtUtc = null);
