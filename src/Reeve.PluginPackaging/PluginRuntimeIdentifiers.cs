using System.Runtime.InteropServices;

namespace Reeve.PluginPackaging;

/// <summary>The runtime identifiers a plugin build that is a native program can have.</summary>
public static class PluginRuntimeIdentifiers
{
    /// <summary>64-bit x86 Linux with glibc.</summary>
    public const string LinuxX64 = "linux-x64";

    /// <summary>64-bit Arm Linux with glibc.</summary>
    public const string LinuxArm64 = "linux-arm64";

    /// <summary>Every accepted runtime identifier.</summary>
    public static IReadOnlyList<string> All { get; } = [LinuxX64, LinuxArm64];

    /// <summary>The runtime identifier of this process, or <see langword="null"/> when no native plugin build runs on this platform.</summary>
    public static string? Current { get; } = (OperatingSystem.IsLinux(), RuntimeInformation.ProcessArchitecture) switch
    {
        (true, Architecture.X64) => LinuxX64,
        (true, Architecture.Arm64) => LinuxArm64,
        _ => null,
    };
}
