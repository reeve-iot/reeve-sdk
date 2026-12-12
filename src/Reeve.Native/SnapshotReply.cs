using Reeve.Adapters.Protocol.Session;

namespace Reeve.Native;

internal sealed class SnapshotReply
{
    public SnapshotPayload? Snapshot { get; set; }
}
