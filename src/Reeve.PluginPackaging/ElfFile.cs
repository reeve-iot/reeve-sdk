using System.Buffers.Binary;
using System.Text;

namespace Reeve.PluginPackaging;

internal sealed class ElfFile
{
    private const int HeaderSize = 64;
    private const int ProgramHeaderSize = 56;
    private const int DynamicEntrySize = 16;
    private const int NeededFileSize = 16;
    private const int NeededVersionSize = 16;
    private const int LongestName = 4096;
    private const int MostNames = 4096;
    private const int MostVersionRecords = 16384;

    private readonly record struct Segment(uint Type, ulong Offset, ulong Address, ulong FileSize);

    private readonly byte[] file;
    private readonly List<Segment> segments = [];
    private readonly List<string> neededLibraries = [];
    private readonly List<string> neededVersions = [];
    private int versionRecords;

    private ElfFile(byte[] file)
    {
        this.file = file;
        ReadSegments();
        const uint Dynamic = 2, InterpreterName = 3;
        if (segments.FirstOrDefault(segment => segment.Type == InterpreterName) is { FileSize: > 0 } interpreter)
            Interpreter = Text(Slice(interpreter.Offset, interpreter.FileSize));
        if (segments.FirstOrDefault(segment => segment.Type == Dynamic) is { FileSize: > 0 } dynamic)
            ReadDynamic(Slice(dynamic.Offset, dynamic.FileSize));
    }

    public string? Interpreter { get; }

    public IReadOnlyList<string> NeededLibraries => neededLibraries;

    public IReadOnlyList<string> NeededVersions => neededVersions;

    public static bool IsElf(ReadOnlySpan<byte> file) => file.StartsWith("\u007fELF"u8);

    public static bool IsFor(ReadOnlySpan<byte> file, ushort machine)
    {
        const byte Bits64 = 2, LittleEndian = 1;
        return file.Length >= HeaderSize && file[4] == Bits64 && file[5] == LittleEndian
            && BinaryPrimitives.ReadUInt16LittleEndian(file[18..]) == machine;
    }

    public static byte[] StartOf(string path)
    {
        var start = new byte[HeaderSize];
        using var stream = File.OpenRead(path);
        return start[..stream.ReadAtLeast(start, start.Length, throwOnEndOfStream: false)];
    }

    public static ElfFile? Read(byte[] file)
    {
        try { return new ElfFile(file); }
        catch (Exception ex) when (ex is ArgumentOutOfRangeException or OverflowException)
        {
            return null;
        }
    }

    private void ReadSegments()
    {
        var table = BinaryPrimitives.ReadUInt64LittleEndian(file.AsSpan(32));
        var count = BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(56));
        for (var index = 0; index < count; index++)
        {
            var header = Slice(checked(table + (ulong)(index * ProgramHeaderSize)), ProgramHeaderSize);
            segments.Add(new Segment(
                BinaryPrimitives.ReadUInt32LittleEndian(header),
                BinaryPrimitives.ReadUInt64LittleEndian(header[8..]),
                BinaryPrimitives.ReadUInt64LittleEndian(header[16..]),
                BinaryPrimitives.ReadUInt64LittleEndian(header[32..])));
        }
    }

    private void ReadDynamic(ReadOnlySpan<byte> entries)
    {
        const ulong End = 0, NeededLibrary = 1, StringTable = 5, VersionTable = 0x6ffffffe, VersionTableCount = 0x6fffffff;
        var names = new List<ulong>();
        ulong strings = 0, versions = 0, versionCount = 0;
        for (var at = 0; at + DynamicEntrySize <= entries.Length; at += DynamicEntrySize)
        {
            var tag = BinaryPrimitives.ReadUInt64LittleEndian(entries[at..]);
            var value = BinaryPrimitives.ReadUInt64LittleEndian(entries[(at + 8)..]);
            if (tag == End) break;
            if (tag == NeededLibrary) names.Add(value);
            if (tag == StringTable) strings = value;
            if (tag == VersionTable) versions = value;
            if (tag == VersionTableCount) versionCount = value;
        }

        if (names.Count == 0 && versionCount == 0) return;
        var texts = Loaded(strings);
        foreach (var name in names)
            Add(neededLibraries, texts, name);
        if (versionCount > 0)
            ReadNeededVersions(Loaded(versions), versionCount, texts);
    }

    private void ReadNeededVersions(ReadOnlySpan<byte> table, ulong fileCount, ReadOnlySpan<byte> texts)
    {
        for (var remaining = fileCount; remaining > 0; remaining--)
        {
            _ = table[..NeededFileSize];
            CountVersionRecord();
            var versionCount = BinaryPrimitives.ReadUInt16LittleEndian(table[2..]);
            if (versionCount > 0)
                ReadVersionsOfOneFile(table[checked((int)BinaryPrimitives.ReadUInt32LittleEndian(table[8..]))..], versionCount, texts);
            var next = BinaryPrimitives.ReadUInt32LittleEndian(table[12..]);
            if (next == 0) return;
            table = table[checked((int)next)..];
        }
    }

    private void ReadVersionsOfOneFile(ReadOnlySpan<byte> table, ushort count, ReadOnlySpan<byte> texts)
    {
        const ushort Weak = 2;
        for (var remaining = count; remaining > 0; remaining--)
        {
            _ = table[..NeededVersionSize];
            CountVersionRecord();
            if ((BinaryPrimitives.ReadUInt16LittleEndian(table[4..]) & Weak) == 0)
                Add(neededVersions, texts, BinaryPrimitives.ReadUInt32LittleEndian(table[8..]));
            var next = BinaryPrimitives.ReadUInt32LittleEndian(table[12..]);
            if (next == 0) return;
            table = table[checked((int)next)..];
        }
    }

    private void CountVersionRecord() =>
        ArgumentOutOfRangeException.ThrowIfGreaterThan(++versionRecords, MostVersionRecords);

    private static void Add(List<string> names, ReadOnlySpan<byte> texts, ulong at)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(names.Count, MostNames);
        names.Add(Text(texts[checked((int)at)..]));
    }

    private ReadOnlySpan<byte> Loaded(ulong address)
    {
        const uint Load = 1;
        var holder = segments.FirstOrDefault(segment =>
            segment.Type == Load && address >= segment.Address && address - segment.Address < segment.FileSize);
        return Slice(checked(holder.Offset + (address - holder.Address)), checked(holder.FileSize - (address - holder.Address)));
    }

    private ReadOnlySpan<byte> Slice(ulong offset, ulong length) =>
        file.AsSpan(checked((int)offset), checked((int)length));

    private static string Text(ReadOnlySpan<byte> bytes)
    {
        var end = bytes.IndexOf((byte)0);
        var text = end < 0 ? bytes : bytes[..end];
        ArgumentOutOfRangeException.ThrowIfGreaterThan(text.Length, LongestName);
        return Encoding.UTF8.GetString(text);
    }
}
