namespace Reeve.Native;

internal static class NativeHandles
{
    public static readonly HandleTable<NativeSession> Sessions = new();
    public static readonly HandleTable<SnapshotReply> Replies = new();
    public static readonly HandleTable<PendingCommand> Commands = new();
}
