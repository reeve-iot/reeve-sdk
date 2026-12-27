using Reeve.Contracts.Devices.Canonical;

namespace Reeve.PluginAbstractions;

public sealed record DiscoveredSwitchChannel(int Index, string Name, string StateKey, bool IsControllable)
{
    /// <summary>Stable identity within the channel list, used to match this channel across re-descriptions.</summary>
    public string? SourceId { get; init; }

    /// <summary>The members of this channel other than <c>isOn</c>, such as an outlet's <c>brightness</c>. A switch or outlet channel
    /// always has <c>isOn</c>, taken from <see cref="StateKey"/> and <see cref="IsControllable"/>, so an entry named <c>isOn</c>
    /// is refused. Null declares no other member.</summary>
    public IReadOnlyList<DiscoveredChannelMember>? Members { get; init; }

    /// <summary>The declaration of this channel for a capability descriptor. A channel with other members lists <c>isOn</c> among
    /// them, from its own state key; an entry named <c>isOn</c> in <see cref="Members"/> throws.</summary>
    public ChannelDeclaration ToChannelDeclaration()
    {
        if (Members is null)
        {
            return new ChannelDeclaration(Index, SourceId, Name, IsControllable);
        }

        if (Members.Any(member => member.Member == "isOn"))
        {
            throw new ArgumentException(
                $"Channel {Index} '{Name}' declares isOn through its state key; it must not list isOn as a member.");
        }

        var members = new List<ChannelMemberDeclaration> { new("isOn", IsControllable) };
        members.AddRange(Members.Select(member => member.ToDeclaration()));
        return new ChannelDeclaration(Index, SourceId, Name, IsControllable) { Members = members };
    }
}

/// <summary>One compartment or cooking zone of an appliance. <see cref="Index"/> is the plugin-assigned stable number of the channel;
/// its members are declared in <see cref="DiscoveredChannelMember"/> form.</summary>
public sealed record DiscoveredApplianceChannel(int Index, string Name)
{
    /// <summary>Stable identity within the channel list, used to match this channel across re-descriptions.</summary>
    public string? SourceId { get; init; }

    /// <summary>The complete list of this channel's members. An appliance channel has no implicit <c>isOn</c>: it exists only as
    /// an entry named <c>isOn</c>, whose <see cref="DiscoveredChannelMember.IsControllable"/> decides whether the channel is
    /// controllable, and a channel without one is not controllable.</summary>
    public IReadOnlyList<DiscoveredChannelMember>? Members { get; init; }

    /// <summary>The declaration of this channel for a capability descriptor. It is controllable exactly when its <c>isOn</c>
    /// entry is, and its member list is always declared, so a channel without an <c>isOn</c> entry has none.</summary>
    public ChannelDeclaration ToChannelDeclaration()
    {
        var members = (Members ?? []).Select(member => member.ToDeclaration()).ToList();
        var isOn = members.FirstOrDefault(member => member.Member == "isOn");
        return new ChannelDeclaration(Index, SourceId, Name, isOn?.Controllable ?? false) { Members = members };
    }
}

/// <summary>One member of a discovered channel, for any device type with channels. <see cref="Member"/> names an entry of
/// <c>CanonicalChannelMembers</c> for the device type, which gives its kind and unit; the range and tokens belong to this
/// channel. A member the catalog does not list for the device type, or listed twice, is refused. The member <c>isOn</c> is an
/// entry only on an appliance channel; a switch or outlet channel declares it through its own state key and never as an entry.</summary>
public sealed record DiscoveredChannelMember(
    string Member, string StateKey, string DisplayName, bool IsControllable,
    double? MinValue = null, double? MaxValue = null, double? Step = null,
    IReadOnlyCollection<string>? AllowedValues = null)
{
    /// <summary>The declaration of this member for a capability descriptor.</summary>
    public ChannelMemberDeclaration ToDeclaration() =>
        new(Member, IsControllable, MinValue, MaxValue, Step, AllowedValues?.ToList());
}

/// <summary>One physical button or dial of a scene controller. Stateless; <see cref="Index"/> is the plugin-assigned
/// opaque ButtonIndex used on that channel's events. A dial has <c>dial.rotated</c> in
/// <see cref="AvailableEventTypes"/>, and may also list button events for its push.</summary>
public sealed record DiscoveredSceneControllerChannel(int Index, string Name, IReadOnlyList<string> AvailableEventTypes)
{
    /// <summary>Stable identity within the button list, used to match this button across re-descriptions.</summary>
    public string? SourceId { get; init; }
}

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
