namespace Reeve.PluginAbstractions;

/// <summary>Optional interface for a plugin that registered something outside Reeve, such as a client at a vendor or a
/// pairing with a device, and must release it when an operator deletes the instance. Delivery is best-effort: the
/// host calls it only while deleting an instance that was running, and never when it stops, disables, reloads, updates
/// or moves one.</summary>
public interface IInstanceRemovalHandler
{
    /// <summary>What deleting this instance also does outside Reeve, in one sentence for the delete dialog; null if
    /// nothing. May run concurrently on pool threads and is abandoned after 2 s, so read local state only, never block,
    /// do not throw.</summary>
    string? DescribeInstanceRemoval() => null;

    /// <summary>Releases what the instance registered. Called after <see cref="IReevePlugin.StopAsync"/> and before the
    /// plugin is disposed, on the same object: configuration, stored secrets and granted network access still work, a
    /// connection lease and the instance's sidecar workloads may be gone, and devices, state and health are no longer
    /// reported. Bounded by 15 s, then cancelled and abandoned; never retried by the host. A failure is recorded and
    /// the instance is deleted all the same. It can run again for the same instance, so treat what is already gone as
    /// released.</summary>
    Task OnInstanceRemovingAsync(CancellationToken cancellationToken);
}
