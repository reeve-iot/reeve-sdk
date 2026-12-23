using Reeve.Contracts.Devices.Canonical;
using Reeve.PluginAbstractions;

namespace Reeve.PluginNative;

/// <summary>A typed command to a device.</summary>
/// <param name="SourceId">The id the plugin gave the device.</param>
/// <param name="Command">The values to set.</param>
public sealed record InputCommandRequest(string SourceId, DeviceCommand Command);

/// <summary>A command in the vendor's own words to a device.</summary>
/// <param name="SourceId">The id the plugin gave the device.</param>
/// <param name="CommandName">The name of the command.</param>
/// <param name="PayloadJson">Its payload, a JSON text.</param>
public sealed record InputCommandRawRequest(string SourceId, string CommandName, string PayloadJson);

/// <summary>Asks for a fresh description of one device.</summary>
/// <param name="SourceId">The id the plugin gave the device.</param>
/// <param name="Options">How thoroughly to look.</param>
public sealed record InputRedescribeRequest(string SourceId, RedescribeOptions Options);

/// <summary>How a fresh description went.</summary>
public enum RedescribeKind
{
    /// <summary>The devices are described in <see cref="InputRedescribeResponse.Devices"/>.</summary>
    Described,

    /// <summary>The plugin cannot describe this device again.</summary>
    NotSupported,

    /// <summary>The device did not answer; <see cref="InputRedescribeResponse.Reason"/> says more.</summary>
    Unreachable,

    /// <summary>Another replica holds the connection to the device.</summary>
    NotOwner,
}

/// <summary>A fresh description of a device.</summary>
/// <param name="Kind">How it went.</param>
public sealed record InputRedescribeResponse(RedescribeKind Kind)
{
    /// <summary>The devices behind the source id, for <see cref="RedescribeKind.Described"/>.</summary>
    public IReadOnlyList<TypedDiscoveredDevice>? Devices { get; init; }

    /// <summary>Source ids that these devices replace.</summary>
    public IReadOnlyList<string>? ReplacesSourceIds { get; init; }

    /// <summary>Which channel of a device replaces which old source.</summary>
    public IReadOnlyList<SourceChannelReplacement>? Replacements { get; init; }

    /// <summary>Why there is no description.</summary>
    public string? Reason { get; init; }
}

/// <summary>Asks what happens on the vendor's side when a device is removed.</summary>
/// <param name="SourceId">The id the plugin gave the device.</param>
public sealed record InputDescribeRemovalRequest(string SourceId);

/// <summary>What happens on the vendor's side when a device is removed.</summary>
/// <param name="Text">One sentence for the person who removes it; left out when nothing happens there.</param>
public sealed record InputDescribeRemovalResponse(string? Text = null);

/// <summary>Devices were removed from the home.</summary>
/// <param name="RemovedSourceIds">The removed ones.</param>
/// <param name="RemainingSourceIds">The devices of the instance that are left.</param>
/// <param name="ActorUserId">Who removed them.</param>
public sealed record InputSourcesRemovedRequest(
    IReadOnlyList<string> RemovedSourceIds, IReadOnlyList<string> RemainingSourceIds, Guid? ActorUserId = null);
