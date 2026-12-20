using System.ComponentModel.DataAnnotations;

namespace Reeve.Contracts.Devices.Canonical;

/// <summary>One gang of a multi-gang <see cref="SwitchDevice"/>. The capability identity is a bracketed,
/// plugin-assigned stable number path (<c>switch.channels[0].isOn</c>): the bracketed number equals <see cref="Index"/>, no +1.</summary>
public sealed record SwitchChannel(
    int Index,
    bool IsOn,
    string? Label = null);

/// <summary>One physical button of a multi-button <see cref="SceneControllerDevice"/>. STATELESS — its
/// interaction is momentary events tagged with <see cref="Index"/> as the ButtonIndex (plugin-assigned stable number, no +1).</summary>
public sealed record ButtonChannel(
    int Index,
    string? Label = null);

/// <summary>One outlet of a metered <see cref="OutletDevice"/>, carrying its own on/off state and optional
/// per-channel metrics. Bracketed plugin-assigned stable number identity (<c>outlet.channels[0].isOn</c>), no +1.</summary>
public sealed record OutletChannel(
    int Index,
    bool IsOn,
    PowerSpec? Power = null,
    string? Label = null)
{
    /// <summary>The brightness of a dimmable outlet, in percent.</summary>
    [CanonicalUnit(CanonicalUnits.Percent), Range(0, 100)]
    public int? Brightness { get; init; }
}

/// <summary>One compartment or cooking zone of an <see cref="ApplianceDevice"/>: a refrigerator cabinet, a cooktop
/// surface or an oven cavity. The index is a plugin-assigned stable number, no +1.</summary>
public sealed record ApplianceChannel(
    int Index,
    string? Label = null)
{
    /// <summary>The temperature the channel is set to hold.</summary>
    [CanonicalUnit(CanonicalUnits.Celsius)]
    public double? TargetTemperature { get; init; }

    /// <summary>The temperature the channel measures.</summary>
    [CanonicalUnit(CanonicalUnits.Celsius), CanonicalRole(CapabilityRole.Reading)]
    public double? CurrentTemperature { get; init; }

    /// <summary>The temperature level the channel is set to, one of the levels the device offers.</summary>
    [CanonicalOpenEnum]
    public string? TemperatureLevel { get; init; }

    /// <summary>Whether the channel is on.</summary>
    [CanonicalRole(CapabilityRole.Reading)]
    public bool? IsOn { get; init; }
}
