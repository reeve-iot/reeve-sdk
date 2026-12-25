namespace Reeve.PluginPackaging;

/// <summary>Checks that the files of a plugin build are a native program the plugin host can start.</summary>
public static class NativeBuildCheck
{
    /// <summary>The library of the plugin host that a native plugin links. It comes from the host and is never in a build.</summary>
    public const string HostLibrary = "libreeve.so.1";

    /// <summary>
    /// The glibc version of the plugin host, the newest one a native plugin may need. It is the one in the image
    /// <c>mcr.microsoft.com/dotnet/aspnet:11.0</c> (Ubuntu 26.04), which <c>backend/Dockerfile</c> in
    /// <c>reeve-iot/reeve</c> names as <c>DOTNET_ASPNET_IMAGE</c>.
    /// </summary>
    public const string HostGlibc = "2.43";

    private const string HostLibraryPrefix = "libreeve.so";
    private const string GlibcVersionPrefix = "GLIBC_";
    private const string Damaged = "is a damaged ELF file";
    private const string OtherArchitecture = "is built for another architecture";

    private readonly record struct Platform(ushort Machine, string Interpreter);

    /// <summary>Says why a host refuses a build.</summary>
    /// <param name="files">The files of the build, as <see cref="PluginBuildDigest.Files"/> returns them.</param>
    /// <param name="executable">The <c>executable</c> of the manifest.</param>
    /// <param name="runtimeIdentifier">The <c>runtimeIdentifier</c> of the build, one of <see cref="PluginRuntimeIdentifiers.All"/>.</param>
    /// <returns>The reason, or <see langword="null"/> when the executable is a dynamically linked glibc program for that platform that needs <see cref="HostLibrary"/>, neither it nor a library in the build needs a newer glibc than <see cref="HostGlibc"/>, no library the executable needs is built for another architecture, and no file is a copy of the host library.</returns>
    public static string? Refusal(IReadOnlyList<PluginBuildFile> files, string executable, string runtimeIdentifier)
    {
        ArgumentNullException.ThrowIfNull(files);
        var platform = PlatformOf(runtimeIdentifier);

        if (files.FirstOrDefault(file => Path.GetFileName(file.RelativePath).StartsWith(HostLibraryPrefix, StringComparison.Ordinal)) is { } library)
            return $"The {runtimeIdentifier} build contains '{library.RelativePath}'. The plugin host provides that library; remove the file.";
        if (files.FirstOrDefault(file => file.RelativePath == executable) is not { } program)
            return $"The {runtimeIdentifier} build has no file '{executable}' at its top.";
        var content = File.ReadAllBytes(program.FullPath);
        if (ProgramProblem(content, platform) is { } problem)
            return $"The executable '{executable}' of the {runtimeIdentifier} build {problem}.";

        var needed = ElfFile.Read(content)!.NeededLibraries;
        return files.Where(file => file != program)
            .Select(file => LibraryProblem(file.FullPath, platform, needed) is { } fault
                ? $"The library '{file.RelativePath}' of the {runtimeIdentifier} build {fault}."
                : null)
            .FirstOrDefault(refusal => refusal is not null);
    }

    internal static bool IsForAnotherArchitecture(string path, string runtimeIdentifier)
    {
        var start = ElfFile.StartOf(path);
        return ElfFile.IsElf(start) && !ElfFile.IsFor(start, PlatformOf(runtimeIdentifier).Machine);
    }

    private static Platform PlatformOf(string runtimeIdentifier) => runtimeIdentifier switch
    {
        PluginRuntimeIdentifiers.LinuxX64 => new Platform(62, "/lib64/ld-linux-x86-64.so.2"),
        PluginRuntimeIdentifiers.LinuxArm64 => new Platform(183, "/lib/ld-linux-aarch64.so.1"),
        _ => throw new ArgumentException($"'{runtimeIdentifier}' is not a runtime identifier of a native plugin build.", nameof(runtimeIdentifier)),
    };

    private static string? ProgramProblem(byte[] file, Platform platform)
    {
        if (!ElfFile.IsElf(file))
            return "is not an ELF program";
        if (!ElfFile.IsFor(file, platform.Machine))
            return OtherArchitecture;
        if (ElfFile.Read(file) is not { } program)
            return Damaged;
        if (program.Interpreter is not { } loader)
            return "is not a dynamically linked program: it is a library or statically linked";
        if (loader != platform.Interpreter)
            return $"needs the loader '{loader}'; build it for glibc, whose loader is '{platform.Interpreter}'";
        return program.NeededLibraries.Contains(HostLibrary)
            ? GlibcProblem(program)
            : $"does not need {HostLibrary}; link it against that library";
    }

    private static string? LibraryProblem(string path, Platform platform, IReadOnlyList<string> needed)
    {
        var start = ElfFile.StartOf(path);
        if (!ElfFile.IsElf(start))
            return null;
        if (!ElfFile.IsFor(start, platform.Machine))
            return needed.Contains(Path.GetFileName(path)) ? OtherArchitecture : null;
        return ElfFile.Read(File.ReadAllBytes(path)) is { } library ? GlibcProblem(library) : Damaged;
    }

    private static string? GlibcProblem(ElfFile file) =>
        file.NeededVersions
            .Where(version => version.StartsWith(GlibcVersionPrefix, StringComparison.Ordinal))
            .Select(version => version[GlibcVersionPrefix.Length..])
            .FirstOrDefault(IsNewerThanTheHost) is { } newer
            ? $"needs glibc {newer}, but the plugin host has glibc {HostGlibc}; build it on a system whose glibc is not newer than that"
            : null;

    private static bool IsNewerThanTheHost(string version) =>
        version.Length > 0 && char.IsAsciiDigit(version[0])
        && !(Version.TryParse(version, out var needed) && needed <= Version.Parse(HostGlibc));
}
