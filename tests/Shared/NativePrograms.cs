using System.Collections.Concurrent;
using System.Diagnostics;

namespace Reeve.Tests.Shared;

internal static class NativePrograms
{
    private const string Plugin = "void reeve_run(void); void _start(void) { reeve_run(); for (;;) { } }";
    private const string Standalone = "void _start(void) { for (;;) { } }";
    private const string PluginOfNewerGlibc = "void reeve_run(void); void newer(void); void _start(void) { reeve_run(); newer(); for (;;) { } }";
    private const string LibraryOfNewerGlibc = "void newer(void); void extra(void) { newer(); }";
    private const string Glibc = "void newer(void) { }";
    private const string Library = "void reeve_run(void) { }";

    private static readonly ConcurrentDictionary<string, Lazy<byte[]>> Built = new();

    public static byte[] ForPlugin(string runtimeIdentifier) =>
        Compile(runtimeIdentifier, Plugin, ["-fPIE", "-pie", LibraryFile(runtimeIdentifier)]);

    public static byte[] AtFixedAddress(string runtimeIdentifier) =>
        Compile(runtimeIdentifier, Plugin, ["-no-pie", LibraryFile(runtimeIdentifier)]);

    public static byte[] ForMusl(string runtimeIdentifier) =>
        Compile(runtimeIdentifier, Plugin, ["-fPIE", "-pie", "-Wl,--dynamic-linker=/lib/ld-musl-x86_64.so.1", LibraryFile(runtimeIdentifier)]);

    public static byte[] ForGlibc(string runtimeIdentifier, string version) =>
        Compile(runtimeIdentifier, PluginOfNewerGlibc,
            ["-fPIE", "-pie", $"-DGLIBC={version}", LibraryFile(runtimeIdentifier), GlibcFile(runtimeIdentifier, version)]);

    public static byte[] LibraryForGlibc(string runtimeIdentifier, string version) =>
        Compile(runtimeIdentifier, LibraryOfNewerGlibc, ["-shared", "-fPIC", $"-DGLIBC={version}", GlibcFile(runtimeIdentifier, version)]);

    public static byte[] WithoutHostLibrary(string runtimeIdentifier) =>
        Compile(runtimeIdentifier, Standalone, ["-fPIE", "-pie"]);

    public static byte[] Static(string runtimeIdentifier) =>
        Compile(runtimeIdentifier, Standalone, ["-static"]);

    public static byte[] HostLibrary(string runtimeIdentifier) =>
        Compile(runtimeIdentifier, Library, ["-shared", "-fPIC", "-Wl,-soname,libreeve.so.1"]);

    private static string LibraryFile(string runtimeIdentifier)
    {
        var path = Path.Combine(Path.GetTempPath(), $"libreeve-{runtimeIdentifier}-{Guid.NewGuid():N}.so");
        File.WriteAllBytes(path, HostLibrary(runtimeIdentifier));
        return path;
    }

    private static string GlibcFile(string runtimeIdentifier, string version)
    {
        var directory = Directory.CreateTempSubdirectory("reeve-glibc-").FullName;
        var versions = Path.Combine(directory, "versions");
        File.WriteAllText(versions, $"GLIBC_{version} {{ global: newer; }};");
        var library = Path.Combine(directory, "libc.so");
        File.WriteAllBytes(library, Compile(runtimeIdentifier, Glibc,
            ["-shared", "-fPIC", "-Wl,-soname,libc.so.6", $"-Wl,--version-script={versions}"]));
        return library;
    }

    private static byte[] Compile(string runtimeIdentifier, string source, string[] arguments)
    {
        var key = string.Join(' ', arguments.Where(argument => argument.StartsWith('-')).Append(runtimeIdentifier).Append(source));
        return Built.GetOrAdd(key, _ => new Lazy<byte[]>(() => Run(runtimeIdentifier, source, arguments))).Value.ToArray();
    }

    private static byte[] Run(string runtimeIdentifier, string source, string[] arguments)
    {
        var directory = Directory.CreateTempSubdirectory("reeve-native-").FullName;
        var sourceFile = Path.Combine(directory, "program.c");
        var output = Path.Combine(directory, "program");
        File.WriteAllText(sourceFile, source);
        var target = runtimeIdentifier == "linux-arm64" ? "aarch64-linux-gnu" : "x86_64-linux-gnu";
        var start = new ProcessStartInfo("clang", [$"--target={target}", "-nostdlib", "-fuse-ld=lld", sourceFile, .. arguments, "-o", output])
        {
            RedirectStandardError = true,
        };
        using var process = Process.Start(start)!;
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        return process.ExitCode == 0 ? File.ReadAllBytes(output) : throw new InvalidOperationException($"clang failed: {error}");
    }
}
