using Reeve.Contracts.Devices.Canonical.Generated;

namespace Reeve.Contracts.Devices.Canonical;

/// <summary>Looks a canonical capability key up in the generated catalogue, across device types.</summary>
public static class CanonicalCapabilityRoles
{
    private static readonly Lazy<IReadOnlyDictionary<string, CanonicalCapabilityDescriptor>> ByKey = new(() =>
    {
        var map = new Dictionary<string, CanonicalCapabilityDescriptor>(StringComparer.Ordinal);
        foreach (var descriptor in CanonicalCapabilityCatalog.All.Values.SelectMany(list => list))
        {
            map.TryAdd(descriptor.Key, descriptor);
        }

        return map;
    });

    /// <summary>The catalogue entry of a canonical key; false for a channel member or a key the catalogue does not declare.</summary>
    public static bool TryGetDescriptor(string key, out CanonicalCapabilityDescriptor descriptor)
    {
        var found = ByKey.Value.TryGetValue(key, out var entry);
        descriptor = entry!;
        return found;
    }

    /// <summary>The declared role, which for a channel-member key is the role of its <see cref="CanonicalChannelMembers"/> entry, else <see cref="CapabilityRole.Control"/> when the instance can be commanded and
    /// <see cref="CapabilityRole.Reading"/> when it cannot. Controllability is per instance, so it cannot live in the catalogue.</summary>
    public static CapabilityRole Resolve(string key, bool controllable) =>
        DeclaredRole(key) is { } declared
            ? declared
            : controllable ? CapabilityRole.Control : CapabilityRole.Reading;

    private static CapabilityRole? DeclaredRole(string key)
    {
        if (TryGetDescriptor(key, out var descriptor))
        {
            return descriptor.Role;
        }

        return CanonicalPropertyKey.TryParseMember(key, out _, out _, out var member) ? member.Role : null;
    }

    /// <summary>As <see cref="Resolve"/>, but null for a key the catalogue does not declare: such a raw property has no
    /// declared meaning, so no tier is claimed for it. A channel key is declared only as <c>isOn</c>; any other channel-member key gives null, so
    /// resolve it with <see cref="Resolve"/>.</summary>
    public static CapabilityRole? ResolveCanonical(string key, bool controllable) =>
        TryGetDescriptor(key, out _) ? Resolve(key, controllable) : null;

    /// <summary>Whether the key is a per-channel state of a multi-channel device (a declared Channel capability or an <c>isOn</c> channel key). A key of another channel member is not a channel state here; use <see cref="CanonicalPropertyKey.TryParseMember"/>.</summary>
    public static bool IsChannelState(string key) =>
        CanonicalPropertyKey.TryParse(key, out _, out _, out _)
        || (TryGetDescriptor(key, out var descriptor) && descriptor.Kind == CapabilityKind.Channel);
}
