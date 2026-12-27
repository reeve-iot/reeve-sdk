namespace Reeve.PluginAbstractions;

/// <summary>Optional interface for a plugin that registered something outside Reeve, such as a client at a vendor or a
/// pairing with a device, and must release it when an operator deletes the instance. The host calls it only while
/// deleting an instance that runs, and never when it stops, disables, reloads, updates or moves one.</summary>
public interface IInstanceRemovalHandler
{
    /// <summary>What deleting this instance also does outside Reeve, in one sentence for the delete dialog; null if
    /// nothing. May run concurrently on pool threads and is abandoned after 2 s, so read local state only, never block,
    /// do not throw.</summary>
    string? DescribeInstanceRemoval() => null;

    /// <summary>Releases what the instance registered. The instance still runs and everything granted to it works; it is
    /// stopped right after, so end your own background work first and register nothing again. Bounded by 15 s, then
    /// cancelled and abandoned. A failure is recorded and does not stop the deletion. Called at most once per deletion,
    /// but a deletion can be repeated, even while an earlier call still runs, so allow that and treat what is already gone
    /// as released.</summary>
    Task OnInstanceRemovingAsync(CancellationToken cancellationToken);
}
