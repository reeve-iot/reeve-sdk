using System.ComponentModel.DataAnnotations;

namespace Reeve.Contracts.Devices.Canonical;

/// <summary>A scene controller / button remote: no controllable state, only momentary events via
/// <c>deviceEventOccurred</c>. A dial of the remote is one of the channels in <c>Buttons</c>.</summary>
public sealed record SceneControllerDevice(
    Guid Id,
    string SourceId,
    string FriendlyName,
    bool Online,
    DateTimeOffset? LastUpdateUtc,
    IReadOnlyList<CanonicalUnmappedProperty>? UnmappedProperties = null,
    [property: CanonicalUnit(CanonicalUnits.Percent), Range(0, 100), CanonicalRole(CapabilityRole.Diagnostic)] double? BatteryLevel = null,
    [property: CanonicalRole(CapabilityRole.Diagnostic)] bool? BatteryLow = null,
    IReadOnlyList<ButtonChannel>? Buttons = null)
    : CanonicalDevice(Id, SourceId, FriendlyName, DeviceType.SceneController, Online, LastUpdateUtc, UnmappedProperties)
{
    /// <summary>The dial last turned or pressed, as its position, counted from 1, among the channels of the remote that
    /// are dials, in the order of the channel list. <see langword="null"/> until a dial is used and on a remote without
    /// dials. It is the last used dial, not the selected one: a remote may change its selected dial without reporting
    /// it.</summary>
    [CanonicalUnit(CanonicalUnits.Index), Range(1, int.MaxValue), CanonicalStep(1)]
    public int? LastUsedDial { get; init; }
}
