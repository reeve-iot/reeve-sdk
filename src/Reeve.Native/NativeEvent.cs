namespace Reeve.Native;

internal static class NativeEvent
{
    public const int SessionEstablished = 1;
    public const int SnapshotSent = 2;
    public const int ConnectFailed = 3;
    public const int SessionFaulted = 4;
    public const int ReconnectScheduled = 5;
    public const int ReauthRequested = 6;
    public const int ServerClosed = 7;
    public const int PreHandshakeFrameDropped = 8;
}
