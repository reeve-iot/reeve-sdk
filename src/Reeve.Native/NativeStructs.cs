using System.Runtime.InteropServices;

namespace Reeve.Native;

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct NativeSessionConfig
{
    public uint StructSize;
    public byte* GatewayUrl;
    public byte* WorkloadToken;
    public byte* InstanceId;
    public byte* AppVersion;
    public byte* SpecHash;
    public byte* ApiSchema;
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct NativeSessionCallbacks
{
    public uint StructSize;
    public void* UserData;
    public delegate* unmanaged<void*, nint, void> BuildSnapshot;
    public delegate* unmanaged<void*, byte*, nint, void> HandleCommand;
    public delegate* unmanaged<void*, int, byte*, void> OnEvent;
}
