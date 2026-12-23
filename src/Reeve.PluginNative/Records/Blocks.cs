using System.Text.Json;
using Reeve.PluginAbstractions.Alerts;

namespace Reeve.PluginNative;

/// <summary>One run of a workflow block.</summary>
/// <param name="BlockTypeId">Which block of the plugin.</param>
/// <param name="Inputs">The values of its inputs by port name.</param>
/// <param name="ExecutionId">The run of the workflow.</param>
/// <param name="UserId">The owner of the workflow; everything the block does is done with their rights.</param>
/// <param name="DeclaredOutputs">The outputs the author of the workflow added to this node, in order; empty for most nodes. The
/// outputs of the block type itself are not among them.</param>
/// <param name="HostTime">The host's time; a block uses it in the place of its own clock.</param>
public sealed record BlockExecuteRequest(
    string BlockTypeId,
    IReadOnlyDictionary<string, JsonElement> Inputs,
    Guid ExecutionId,
    Guid UserId,
    IReadOnlyList<string> DeclaredOutputs,
    DateTimeOffset HostTime)
{
    /// <summary>The node of the workflow.</summary>
    public string? NodeId { get; init; }

    /// <summary>The type each input with a value has in this workflow.</summary>
    public IReadOnlyDictionary<string, string>? InputTypes { get; init; }
}

/// <summary>What a block gives.</summary>
/// <param name="Outputs">The values of its outputs by port name.</param>
public sealed record BlockExecuteResponse(IReadOnlyDictionary<string, JsonElement> Outputs);

/// <summary>Asks for the plain values of a secret input.</summary>
/// <param name="Input">The name of the input.</param>
/// <param name="Value">The value the block got for it.</param>
public sealed record BlockSecretRequest(string Input, IReadOnlyDictionary<string, string> Value);

/// <summary>The plain values of a secret input.</summary>
/// <param name="Values">The entries by key.</param>
public sealed record BlockSecretResponse(IReadOnlyDictionary<string, string> Values);

/// <summary>Starts an alert subscriber.</summary>
/// <param name="SubscriptionId">The subscription. Several of one subscriber can be there at the same time.</param>
/// <param name="Subscriber">Its name in the declaration of the plugin.</param>
public sealed record AlertSubscribeRequest(Guid SubscriptionId, string Subscriber);

/// <summary>An alert for a subscriber.</summary>
/// <param name="SubscriptionId">The subscription. Several of one subscriber can be there at the same time.</param>
/// <param name="Subscriber">Its name in the declaration of the plugin.</param>
/// <param name="Alert">The alert.</param>
public sealed record AlertDeliverRequest(Guid SubscriptionId, string Subscriber, RepairsIssueRaisedEvent Alert);

/// <summary>Ends an alert subscriber.</summary>
/// <param name="SubscriptionId">The subscription. Several of one subscriber can be there at the same time.</param>
/// <param name="Subscriber">Its name in the declaration of the plugin.</param>
public sealed record AlertUnsubscribeRequest(Guid SubscriptionId, string Subscriber);
