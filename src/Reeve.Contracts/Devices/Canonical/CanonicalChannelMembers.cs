using Reeve.Contracts.Devices.Canonical.Generated;

namespace Reeve.Contracts.Devices.Canonical;

/// <summary>The catalog of the members a channel of a device type carries, such as <c>isOn</c> of a switch channel or
/// <c>targetTemperature</c> of an appliance channel. A member is addressed as <c>&lt;root&gt;.channels[&lt;n&gt;].&lt;member&gt;</c> and
/// has the kind, unit and range its descriptor lists; <c>isOn</c> is a Toggle, other members are not.
/// <see cref="CanonicalCapabilityRoles.Resolve"/> knows the role of a member key; <see cref="CanonicalCapabilityRoles.TryGetDescriptor"/> does not.</summary>
public static class CanonicalChannelMembers
{
    private static readonly IReadOnlyDictionary<string, CanonicalCapabilityDescriptor> ByRootAndMember = Build();

    /// <summary>The members of the channels of <paramref name="deviceType"/>; empty when it has none. Each descriptor key is
    /// <c>&lt;root&gt;.channels[].&lt;member&gt;</c>.</summary>
    public static IReadOnlyList<CanonicalCapabilityDescriptor> For(DeviceType deviceType) =>
        CanonicalCapabilityCatalog.ChannelMembers.TryGetValue(deviceType, out var members) ? members : [];

    /// <summary>Finds the catalog entry of a channel member by the root of a device type key (<c>outlet</c>) and the member name
    /// (<c>brightness</c>).</summary>
    public static bool TryGet(string deviceTypePath, string member, out CanonicalCapabilityDescriptor descriptor)
    {
        if (deviceTypePath is not null && member is not null
            && ByRootAndMember.TryGetValue(deviceTypePath + ".channels[]." + member, out var found))
        {
            descriptor = found;
            return true;
        }

        descriptor = null!;
        return false;
    }

    private static Dictionary<string, CanonicalCapabilityDescriptor> Build()
    {
        var map = new Dictionary<string, CanonicalCapabilityDescriptor>(StringComparer.Ordinal);
        foreach (var members in CanonicalCapabilityCatalog.ChannelMembers.Values)
        {
            foreach (var member in members)
            {
                map[member.Key] = member;
            }
        }

        return map;
    }
}
