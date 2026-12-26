using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json.Serialization;
using Reeve.Contracts;
using Reeve.Contracts.Devices.Canonical;
using Reeve.Contracts.Devices.Canonical.Generated;
using Reeve.PluginAbstractions;

namespace Reeve.NativeCodegen;

internal static class Devices
{
    public static string WithKeys(string page) => Section.Replace(page, "<!-- <keys> -->", "<!-- </keys> -->", Keys());

    private static string Keys()
    {
        var kinds = typeof(TypedDiscoveredDevice).GetCustomAttributes<JsonDerivedTypeAttribute>()
            .ToDictionary(kind => kind.DerivedType.Name, kind => (string)kind.TypeDiscriminator!);
        var sections = CanonicalCapabilityCatalog.All.OrderBy(device => device.Key.ToString(), StringComparer.Ordinal)
            .Select(device => Device(device.Key, kinds[$"Discovered{device.Key}Device"], device.Value));
        return string.Join("\n", sections);
    }

    private static string Device(DeviceType type, string kind, IReadOnlyList<CanonicalCapabilityDescriptor> capabilities)
    {
        var members = CanonicalCapabilityCatalog.ChannelMembers.GetValueOrDefault(type, []);
        var rows = capabilities.Where(capability => capability.Kind != CapabilityKind.Channel).Concat(members)
            .Select(capability => new[] { $"`{capability.Key}`", $"`{capability.Kind}`", Values(capability) });
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"### {type}\n\n");
        text.Append(CultureInfo.InvariantCulture, $"Described with `deviceKind` `{kind}` as `Discovered{type}Device`, reported with `type` `{type}` as `{type}Device`.\n\n");
        return text.Append(Table.Of(["Key", "Kind", "Values"], rows)).ToString();
    }

    private static string Values(CanonicalCapabilityDescriptor capability)
    {
        if (capability.AllowedTokens is { } tokens)
        {
            return string.Join(", ", tokens.Select(token => $"`{token}`"));
        }

        var limits = (capability.Min, capability.Max) switch
        {
            ({ } min, { } max) => $"{Number(min)} to {Number(max)}",
            ({ } min, null) => $"{Number(min)} or more",
            (null, { } max) => $"up to {Number(max)}",
            _ => null,
        };
        var step = capability.Step is { } size ? $"in steps of {Number(size)}" : null;
        var unit = capability.Unit is { } name ? $"`{name}`" : null;
        return string.Join(", ", new[] { limits, step, unit }.OfType<string>());
    }

    private static string Number(double value) => value.ToString(CultureInfo.InvariantCulture);
}
