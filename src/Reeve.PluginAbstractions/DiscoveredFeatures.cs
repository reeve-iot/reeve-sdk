using Reeve.Contracts.Devices.Canonical;

namespace Reeve.PluginAbstractions;

public sealed record DiscoveredSwitchChannel(int Index, string Name, string StateKey, bool IsControllable)
{
    /// <summary>Stable identity within the channel list, used to match this channel across re-descriptions.</summary>
    public string? SourceId { get; init; }
}

/// <summary>One compartment or cooking zone of an appliance. Each feature carries its own range, so channels of one appliance
/// can differ (a refrigerator and its freezer). <see cref="Index"/> is the plugin-assigned stable number of the channel.</summary>
public sealed record DiscoveredApplianceChannel(int Index, string Name)
{
    /// <summary>Stable identity within the channel list, used to match this channel across re-descriptions.</summary>
    public string? SourceId { get; init; }

    /// <summary>The temperature this channel is set to hold, with its own range.</summary>
    public DiscoveredNumericFeature? TargetTemperature { get; init; }

    /// <summary>The temperature this channel measures.</summary>
    public DiscoveredNumericFeature? CurrentTemperature { get; init; }

    /// <summary>The temperature levels this channel offers and the one it is set to.</summary>
    public DiscoveredEnumFeature? TemperatureLevel { get; init; }

    /// <summary>Whether this channel is on.</summary>
    public DiscoveredToggleFeature? IsOn { get; init; }
}

/// <summary>One physical button of a scene controller. Stateless; <see cref="Index"/> is the plugin-assigned opaque
/// ButtonIndex used on that button's events.</summary>
public sealed record DiscoveredSceneControllerChannel(int Index, string Name, IReadOnlyList<string> AvailableEventTypes)
{
    /// <summary>Stable identity within the button list, used to match this button across re-descriptions.</summary>
    public string? SourceId { get; init; }
}

/// <summary>The dimming level of one channel of a discovered outlet; <see cref="ChannelIndex"/> is the
/// <see cref="DiscoveredSwitchChannel.Index"/> of the channel it belongs to.</summary>
public sealed record DiscoveredChannelBrightness(int ChannelIndex, DiscoveredNumericFeature Brightness);

public sealed record DiscoveredToggleFeature(string StateKey, string DisplayName, bool IsControllable);

public sealed record DiscoveredNumericFeature(
    string StateKey, string DisplayName, bool IsControllable,
    double? MinValue = null, double? MaxValue = null, double? Step = null, string? Unit = null);

public sealed record DiscoveredEnumFeature(
    string StateKey, string DisplayName, bool IsControllable,
    IReadOnlyCollection<string> AllowedValues)
{
    /// <summary>Per-option source ids (and canonical meaning where the key declares a vocabulary), keyed by a token in <see cref="AllowedValues"/>.
    /// Invalid entries are dropped by the framework, never thrown on.</summary>
    public IReadOnlyList<CapabilityOption>? Options { get; init; }
}

/// <summary>Several of the offered options at once. Unlike <see cref="DiscoveredEnumFeature"/> the options are
/// free device strings validated against no canonical vocabulary — a vacuum's room names are the first user.</summary>
public sealed record DiscoveredTokenSetFeature(
    string StateKey, string DisplayName, bool IsControllable, IReadOnlyCollection<string> AllowedValues)
{
    /// <summary>Per-option source ids (and canonical meaning where the key declares a vocabulary), keyed by
    /// a token in <see cref="AllowedValues"/>.</summary>
    public IReadOnlyList<CapabilityOption>? Options { get; init; }
}

public sealed record DiscoveredTextFeature(string StateKey, string DisplayName, bool IsControllable);

public sealed record DiscoveredColorFeature(
    string RedKey, string GreenKey, string BlueKey, string DisplayName, bool IsControllable);

public sealed record DiscoveredUnmappedProperty(
    string Key, string DisplayName, bool IsControllable, string ValueType,
    string? CurrentValue = null, IReadOnlyCollection<string>? AllowedValues = null,
    string? Unit = null, string? Description = null);
