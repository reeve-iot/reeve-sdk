namespace Reeve.Native;

internal static class NativeStatus
{
    public const int Ok = 0;
    public const int FrameDropped = 1;
    public const int InvalidArgument = -1;
    public const int InvalidJson = -2;
    public const int InvalidHandle = -3;
    public const int InvalidState = -4;
    public const int ReentrantCall = -5;
    public const int Internal = -100;
}
