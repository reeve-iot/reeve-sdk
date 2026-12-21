namespace Reeve.PluginAbstractions;

/// <summary>Optional interface making a plugin instance PEER-CALLABLE by another plugin. A plugin instance
/// implements it in its pool process and the host calls it through the pool. Only <see cref="string"/> crosses the boundary between caller and producer.</summary>
public interface IPeerCallHandler
{
    /// <summary>True when this instance currently accepts peer calls. Implementers default true; an
    /// implementer overrides it to false to stop being advertised as peer-callable.</summary>
    bool ExposesPeerCalls => true;

    /// <summary>Handles one peer call; the producer owns the meaning of <paramref name="payload"/> and the
    /// reply. Throwing surfaces as a generic <see cref="PeerInvokeException"/> — the host never leaks the producer's internal message or stack.</summary>
    Task<string> HandlePeerCallAsync(PeerCallContext caller, string payload, CancellationToken ct);
}

/// <summary>Identity of the plugin instance that initiated a peer call.</summary>
public sealed record PeerCallContext(string CallerPluginTypeId, Guid CallerInstanceId);
