using System.Buffers.Binary;
using System.Text;

namespace Reeve.PluginPackaging;

/// <summary>Checks that the files of a plugin build are a native program the plugin host can start.</summary>
public static class NativeBuildCheck
{
    /// <summary>The library of the plugin host that a native plugin links. It comes from the host and is never in a build.</summary>
    public const string HostLibrary = "libreeve.so.1";

    private const string HostLibraryPrefix = "libreeve.so";
    private const int HeaderSize = 64;
    private const int ProgramHeaderSize = 56;
    private const int DynamicEntrySize = 16;

    private readonly record struct Platform(ushort Machine, string Interpreter);

    private readonly record struct Segment(uint Type, ulong Offset, ulong Address, ulong FileSize);

    /// <summary>Says why a host refuses a build.</summary>
    /// <param name="files">The files of the build, as <see cref="PluginBuildDigest.Files"/> returns them.</param>
    /// <param name="executable">The <c>executable</c> of the manifest.</param>
    /// <param name="runtimeIdentifier">The <c>runtimeIdentifier</c> of the build, one of <see cref="PluginRuntimeIdentifiers.All"/>.</param>
    /// <returns>The reason, or <see langword="null"/> when the executable is a dynamically linked glibc program for that platform that needs <see cref="HostLibrary"/>, and no file is a copy of that library.</returns>
    public static string? Refusal(IReadOnlyList<PluginBuildFile> files, string executable, string runtimeIdentifier)
    {
        ArgumentNullException.ThrowIfNull(files);
        var platform = PlatformOf(runtimeIdentifier);

        if (files.FirstOrDefault(file => Path.GetFileName(file.RelativePath).StartsWith(HostLibraryPrefix, StringComparison.Ordinal)) is { } library)
            return $"The {runtimeIdentifier} build contains '{library.RelativePath}'. The plugin host provides that library; remove the file.";
        if (files.FirstOrDefault(file => file.RelativePath == executable) is not { } program)
            return $"The {runtimeIdentifier} build has no file '{executable}' at its top.";

        string? problem;
        try { problem = Problem(File.ReadAllBytes(program.FullPath), platform); }
        catch (Exception ex) when (ex is ArgumentOutOfRangeException or OverflowException)
        {
            problem = "is a damaged ELF file";
        }
        return problem is null ? null : $"The executable '{executable}' of the {runtimeIdentifier} build {problem}.";
    }

    private static Platform PlatformOf(string runtimeIdentifier) => runtimeIdentifier switch
    {
        PluginRuntimeIdentifiers.LinuxX64 => new Platform(62, "/lib64/ld-linux-x86-64.so.2"),
        PluginRuntimeIdentifiers.LinuxArm64 => new Platform(183, "/lib/ld-linux-aarch64.so.1"),
        _ => throw new ArgumentException($"'{runtimeIdentifier}' is not a runtime identifier of a native plugin build.", nameof(runtimeIdentifier)),
    };

    private static string? Problem(ReadOnlySpan<byte> file, Platform platform)
    {
        if (!file.StartsWith("\u007fELF"u8))
            return "is not an ELF program";
        const byte Bits64 = 2, LittleEndian = 1;
        if (file.Length < HeaderSize || file[4] != Bits64 || file[5] != LittleEndian
            || BinaryPrimitives.ReadUInt16LittleEndian(file[18..]) != platform.Machine)
            return "is built for another architecture";

        const uint Dynamic = 2, Interpreter = 3;
        var segments = Segments(file);
        if (segments.FirstOrDefault(segment => segment.Type == Interpreter) is not { FileSize: > 0 } interpreter)
            return "is not a dynamically linked program: it is a library or statically linked";
        var loader = Text(Slice(file, interpreter.Offset, interpreter.FileSize));
        if (loader != platform.Interpreter)
            return $"needs the loader '{loader}'; build it for glibc, whose loader is '{platform.Interpreter}'";
        return segments.FirstOrDefault(segment => segment.Type == Dynamic) is { FileSize: > 0 } dynamic
            && Needed(file, segments, dynamic).Contains(HostLibrary)
            ? null
            : $"does not need {HostLibrary}; link it against that library";
    }

    private static List<Segment> Segments(ReadOnlySpan<byte> file)
    {
        var table = BinaryPrimitives.ReadUInt64LittleEndian(file[32..]);
        var count = BinaryPrimitives.ReadUInt16LittleEndian(file[56..]);
        var segments = new List<Segment>(count);
        for (var index = 0; index < count; index++)
        {
            var header = Slice(file, checked(table + (ulong)(index * ProgramHeaderSize)), ProgramHeaderSize);
            segments.Add(new Segment(
                BinaryPrimitives.ReadUInt32LittleEndian(header),
                BinaryPrimitives.ReadUInt64LittleEndian(header[8..]),
                BinaryPrimitives.ReadUInt64LittleEndian(header[16..]),
                BinaryPrimitives.ReadUInt64LittleEndian(header[32..])));
        }
        return segments;
    }

    private static List<string> Needed(ReadOnlySpan<byte> file, List<Segment> segments, Segment dynamic)
    {
        const ulong End = 0, NeededLibrary = 1, StringTable = 5;
        var entries = Slice(file, dynamic.Offset, dynamic.FileSize);
        var names = new List<ulong>();
        var strings = 0UL;
        for (var at = 0; at + DynamicEntrySize <= entries.Length; at += DynamicEntrySize)
        {
            var tag = BinaryPrimitives.ReadUInt64LittleEndian(entries[at..]);
            var value = BinaryPrimitives.ReadUInt64LittleEndian(entries[(at + 8)..]);
            if (tag == End) break;
            if (tag == NeededLibrary) names.Add(value);
            if (tag == StringTable) strings = value;
        }

        const uint Load = 1;
        var holder = segments.FirstOrDefault(segment =>
            segment.Type == Load && strings >= segment.Address && strings - segment.Address < segment.FileSize);
        var table = Slice(file, checked(holder.Offset + (strings - holder.Address)), holder.FileSize - (strings - holder.Address));
        var needed = new List<string>(names.Count);
        foreach (var name in names)
            needed.Add(Text(table[checked((int)name)..]));
        return needed;
    }

    private static ReadOnlySpan<byte> Slice(ReadOnlySpan<byte> file, ulong offset, ulong length) =>
        file.Slice(checked((int)offset), checked((int)length));

    private static string Text(ReadOnlySpan<byte> bytes)
    {
        var end = bytes.IndexOf((byte)0);
        return Encoding.UTF8.GetString(end < 0 ? bytes : bytes[..end]);
    }
}
