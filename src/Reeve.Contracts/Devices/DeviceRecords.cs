using System.Text.Json;
using Reeve.Contracts.Devices.Canonical;

namespace Reeve.Contracts.Devices;

/// <summary>A logical device at list weight, as the plugin host services return it.</summary>
public sealed record DeviceSummary
{
    /// <summary>The logical device id.</summary>
    public required Guid Id { get; init; }

    /// <summary>The id the device source reports for it.</summary>
    public required string SourceId { get; init; }

    /// <summary>The name the household sees.</summary>
    public required string FriendlyName { get; init; }

    /// <summary>The canonical device type name, one of <see cref="DeviceTypes"/>.</summary>
    public required string DeviceType { get; init; }

    /// <summary>The availability label of the device.</summary>
    public required string Availability { get; init; }

    /// <summary>The room the device is in, or null.</summary>
    public required Guid? RoomId { get; init; }

    /// <summary>The name of the room the device is in, or null.</summary>
    public required string? RoomName { get; init; }

    /// <summary>The category the device is filed under, or null.</summary>
    public required Guid? CategoryId { get; init; }

    /// <summary>The key of the category, or null.</summary>
    public required string? CategoryKey { get; init; }

    /// <summary>The name of the category, or null.</summary>
    public required string? CategoryName { get; init; }

    /// <summary>When the device state was captured, or null when none was.</summary>
    public required DateTimeOffset? CapturedAtUtc { get; init; }

    /// <summary>When the device was last heard from, or null.</summary>
    public required DateTimeOffset? LastSeenAtUtc { get; init; }

    /// <summary>The freshness label of the state.</summary>
    public required string Freshness { get; init; }

    /// <summary>Whether the caller may send the device a command.</summary>
    public required bool IsControllable { get; init; }

    /// <summary>What the caller may do with the device.</summary>
    public required EffectiveDeviceAccess EffectiveAccess { get; init; }

    /// <summary>The vendor properties that have no canonical key.</summary>
    public required IReadOnlyCollection<DeviceUnmappedProperty> UnmappedProperties { get; init; }

    /// <summary>The capabilities of the device, or null when the list does not carry them.</summary>
    public required IReadOnlyCollection<DeviceCapability>? Capabilities { get; init; }

    /// <summary>The per-instance capability descriptor, or null.</summary>
    public required CapabilityAvailabilityDescriptor? AvailabilityDescriptor { get; init; }

    /// <summary>The canonical state by capability key, or null.</summary>
    public required IReadOnlyDictionary<string, CanonicalCapabilityStateValue?>? CanonicalState { get; init; }

    /// <summary>The type id of the plugin that provides the device, or null.</summary>
    public required string? PluginTypeId { get; init; }

    /// <summary>The display name of the plugin that provides the device, or null.</summary>
    public required string? PluginDisplayName { get; init; }

    /// <summary>Whose position this device reports; null for ordinary devices.</summary>
    public required DeviceLocationSubject? LocationSubject { get; init; }

    /// <summary>True for a sensor or presence reporter whose last report is older than a long window, so its last value
    /// is not current. Independent of <see cref="Availability"/>.</summary>
    public required bool Silent { get; init; }

    /// <summary>When the device was retired, or null.</summary>
    public required DateTimeOffset? RetiredAtUtc { get; init; }

    /// <summary>The device that replaced this one, or null.</summary>
    public required Guid? ReplacedByDeviceId { get; init; }

    /// <summary>The name of the device that replaced this one, or null.</summary>
    public required string? ReplacedByFriendlyName { get; init; }

    /// <summary>True when the replacing device was removed.</summary>
    public required bool ReplacementRemoved { get; init; }

    /// <summary>True when the household keeps this device out of the room and home average temperature.</summary>
    public required bool ExcludeFromAverageTemperature { get; init; }

    /// <summary>The newest recorded press of a button or scene device; null for any other device and for one that has
    /// never been pressed.</summary>
    public required DeviceLastEvent? LastEvent { get; init; }
}

/// <summary>A logical device with its state, capabilities and recent commands, as the plugin host services return it.</summary>
public sealed record DeviceDetail
{
    /// <summary>The logical device id.</summary>
    public required Guid Id { get; init; }

    /// <summary>The id the device source reports for it.</summary>
    public required string SourceId { get; init; }

    /// <summary>The name the household sees.</summary>
    public required string FriendlyName { get; init; }

    /// <summary>The canonical device type name, one of <see cref="DeviceTypes"/>.</summary>
    public required string DeviceType { get; init; }

    /// <summary>The availability label of the device.</summary>
    public required string Availability { get; init; }

    /// <summary>The room the device is in, or null.</summary>
    public required Guid? RoomId { get; init; }

    /// <summary>The name of the room the device is in, or null.</summary>
    public required string? RoomName { get; init; }

    /// <summary>The category the device is filed under, or null.</summary>
    public required Guid? CategoryId { get; init; }

    /// <summary>The key of the category, or null.</summary>
    public required string? CategoryKey { get; init; }

    /// <summary>The name of the category, or null.</summary>
    public required string? CategoryName { get; init; }

    /// <summary>When the device state was captured, or null when none was.</summary>
    public required DateTimeOffset? CapturedAtUtc { get; init; }

    /// <summary>When the device was last heard from, or null.</summary>
    public required DateTimeOffset? LastSeenAtUtc { get; init; }

    /// <summary>The freshness label of the state.</summary>
    public required string Freshness { get; init; }

    /// <summary>The device state as JSON, or null when it has none.</summary>
    public required JsonElement? State { get; init; }

    /// <summary>Whether the caller may send the device a command.</summary>
    public required bool IsControllable { get; init; }

    /// <summary>The capabilities of the device.</summary>
    public required IReadOnlyCollection<DeviceCapability> Capabilities { get; init; }

    /// <summary>What the caller may do with the device.</summary>
    public required EffectiveDeviceAccess EffectiveAccess { get; init; }

    /// <summary>The vendor properties that have no canonical key.</summary>
    public required IReadOnlyCollection<DeviceUnmappedProperty> UnmappedProperties { get; init; }

    /// <summary>The device's most recent commands.</summary>
    public required IReadOnlyCollection<DeviceCommandLogEntry> RecentCommands { get; init; }

    /// <summary>The per-instance capability descriptor, or null.</summary>
    public required CapabilityAvailabilityDescriptor? AvailabilityDescriptor { get; init; }

    /// <summary>The canonical state by capability key, or null.</summary>
    public required IReadOnlyDictionary<string, CanonicalCapabilityStateValue?>? CanonicalState { get; init; }

    /// <summary>The type id of the plugin that provides the device, or null.</summary>
    public required string? PluginTypeId { get; init; }

    /// <summary>The display name of the plugin that provides the device, or null.</summary>
    public required string? PluginDisplayName { get; init; }

    /// <summary>Whose position this device reports; null for ordinary devices.</summary>
    public required DeviceLocationSubject? LocationSubject { get; init; }

    /// <summary>The household's own freshness window for this device in seconds, or null when none is set.</summary>
    public required int? FreshnessTtlSecondsOverride { get; init; }

    /// <summary>The freshness window in force: the override when set, else the one the device type resolves to.</summary>
    public required int? FreshnessTtlSecondsEffective { get; init; }

    /// <summary>When the device was retired, or null.</summary>
    public required DateTimeOffset? RetiredAtUtc { get; init; }

    /// <summary>The device that replaced this one, or null.</summary>
    public required Guid? ReplacedByDeviceId { get; init; }

    /// <summary>The name of the device that replaced this one, or null.</summary>
    public required string? ReplacedByFriendlyName { get; init; }

    /// <summary>True when the replacing device was removed.</summary>
    public required bool ReplacementRemoved { get; init; }

    /// <summary>True when the household keeps this device out of the room and home average temperature.</summary>
    public required bool ExcludeFromAverageTemperature { get; init; }
}

/// <summary>When a button or scene device was last pressed and which button, when the producer named one.</summary>
public sealed record DeviceLastEvent
{
    /// <summary>When the press happened.</summary>
    public required DateTimeOffset OccurredAtUtc { get; init; }

    /// <summary>The button that was pressed, or null when the producer named none.</summary>
    public required int? ButtonIndex { get; init; }
}

/// <summary>One capability a device offers.</summary>
public sealed record DeviceCapability
{
    /// <summary>The canonical capability key.</summary>
    public required string CapabilityKey { get; init; }

    /// <summary>The name of the capability.</summary>
    public required string DisplayName { get; init; }

    /// <summary>The household's name for the capability, or null.</summary>
    public required string? FriendlyName { get; init; }

    /// <summary>Whether the capability accepts commands.</summary>
    public required bool IsControllable { get; init; }

    /// <summary>The unit of the value, or null.</summary>
    public required string? Unit { get; init; }

    /// <summary>The values the capability accepts, or null when it is not an enumeration.</summary>
    public required IReadOnlyCollection<string>? AllowedValues { get; init; }
}

/// <summary>What a user may do with one device.</summary>
public sealed record EffectiveDeviceAccess
{
    /// <summary>The device the access is for.</summary>
    public required Guid DeviceId { get; init; }

    /// <summary>Whether the user may see the device.</summary>
    public required bool CanView { get; init; }

    /// <summary>Whether the user may command the device.</summary>
    public required bool CanControl { get; init; }

    /// <summary>Where the decision came from.</summary>
    public required string ResolutionSource { get; init; }

    /// <summary>The override mode in force, or null.</summary>
    public required string? OverrideMode { get; init; }

    /// <summary>Whether the access is limited to a time window.</summary>
    public required bool IsTimeRestricted { get; init; }

    /// <summary>Whether now is inside the allowed window; true when the access is not time-restricted.</summary>
    public required bool IsWithinAllowedWindow { get; init; }
}

/// <summary>A vendor property of a device that has no canonical key.</summary>
public sealed record DeviceUnmappedProperty
{
    /// <summary>The vendor key.</summary>
    public required string Key { get; init; }

    /// <summary>The name of the property.</summary>
    public required string DisplayName { get; init; }

    /// <summary>The name of the value type.</summary>
    public required string ValueType { get; init; }

    /// <summary>The current value, or null.</summary>
    public required object? CurrentValue { get; init; }

    /// <summary>The values the property accepts, or null.</summary>
    public required IReadOnlyCollection<string>? AllowedValues { get; init; }

    /// <summary>The lowest accepted number, or null.</summary>
    public required double? MinValue { get; init; }

    /// <summary>The highest accepted number, or null.</summary>
    public required double? MaxValue { get; init; }

    /// <summary>True when the property cannot be written.</summary>
    public required bool IsReadOnly { get; init; }

    /// <summary>The unit of the value, or null.</summary>
    public required string? Unit { get; init; }

    /// <summary>What the property is, or null.</summary>
    public required string? Description { get; init; }
}

/// <summary>A dispatched command's log entry. A <see cref="Status"/> of <c>Failed</c> means the plugin reported that the
/// command was not carried out, and <see cref="FailureReason"/> says why.</summary>
public sealed record DeviceCommandResult
{
    /// <summary>The id of the command log entry.</summary>
    public required Guid CommandLogId { get; init; }

    /// <summary>The device the command went to.</summary>
    public required Guid DeviceId { get; init; }

    /// <summary>The name of the command.</summary>
    public required string CommandName { get; init; }

    /// <summary>The status of the command.</summary>
    public required string Status { get; init; }

    /// <summary>Why the command failed, or null.</summary>
    public required string? FailureReason { get; init; }

    /// <summary>When the command was created.</summary>
    public required DateTimeOffset CreatedAtUtc { get; init; }

    /// <summary>When the command completed, or null while it has not.</summary>
    public required DateTimeOffset? CompletedAtUtc { get; init; }
}

/// <summary>One entry of a device's recent command log.</summary>
public sealed record DeviceCommandLogEntry
{
    /// <summary>The id of the log entry.</summary>
    public required Guid Id { get; init; }

    /// <summary>The name of the command.</summary>
    public required string CommandName { get; init; }

    /// <summary>The status of the command.</summary>
    public required string Status { get; init; }

    /// <summary>The command payload as JSON, or null.</summary>
    public required string? PayloadJson { get; init; }

    /// <summary>Why the command failed, or null.</summary>
    public required string? FailureReason { get; init; }

    /// <summary>When the command was created.</summary>
    public required DateTimeOffset CreatedAtUtc { get; init; }

    /// <summary>When the command completed, or null while it has not.</summary>
    public required DateTimeOffset? CompletedAtUtc { get; init; }
}

/// <summary>A device's telemetry and state changes over a window.</summary>
public sealed record DeviceHistory
{
    /// <summary>The device the history is of.</summary>
    public required Guid DeviceId { get; init; }

    /// <summary>The start of the window.</summary>
    public required DateTimeOffset FromUtc { get; init; }

    /// <summary>The end of the window.</summary>
    public required DateTimeOffset ToUtc { get; init; }

    /// <summary>The telemetry samples in the window.</summary>
    public required IReadOnlyCollection<DeviceTelemetrySample> Telemetry { get; init; }

    /// <summary>The state changes in the window.</summary>
    public required IReadOnlyCollection<DeviceStateEvent> StateEvents { get; init; }
}

/// <summary>One telemetry sample of a device.</summary>
public sealed record DeviceTelemetrySample
{
    /// <summary>The id of the sample.</summary>
    public required Guid Id { get; init; }

    /// <summary>When the sample was recorded.</summary>
    public required DateTimeOffset RecordedAtUtc { get; init; }

    /// <summary>The name of the metric.</summary>
    public required string MetricName { get; init; }

    /// <summary>The numeric value, or null.</summary>
    public required double? NumericValue { get; init; }

    /// <summary>The text value, or null.</summary>
    public required string? TextValue { get; init; }

    /// <summary>The boolean value, or null.</summary>
    public required bool? BoolValue { get; init; }

    /// <summary>The unit of the value, or null.</summary>
    public required string? Unit { get; init; }

    /// <summary>The quality of the reading, or null.</summary>
    public required string? Quality { get; init; }
}

/// <summary>One change of a device state property.</summary>
public sealed record DeviceStateEvent
{
    /// <summary>The id of the event.</summary>
    public required Guid Id { get; init; }

    /// <summary>When the change happened.</summary>
    public required DateTimeOffset OccurredAtUtc { get; init; }

    /// <summary>The property that changed.</summary>
    public required string StateProperty { get; init; }

    /// <summary>The value before the change, or null.</summary>
    public required string? PreviousValue { get; init; }

    /// <summary>The value after the change, or null.</summary>
    public required string? NewValue { get; init; }

    /// <summary>What reported the change.</summary>
    public required string EventSource { get; init; }
}

/// <summary>The window and metric a device history is read for; every member is optional.</summary>
public sealed record DeviceHistoryFilter
{
    /// <summary>Only this metric, or every metric when null.</summary>
    public string? MetricName { get; init; }

    /// <summary>The start of the window, or the host's default when null.</summary>
    public DateTimeOffset? FromUtc { get; init; }

    /// <summary>The end of the window, or the host's default when null.</summary>
    public DateTimeOffset? ToUtc { get; init; }

    /// <summary>The most entries to return.</summary>
    public int Limit { get; init; } = 200;
}
