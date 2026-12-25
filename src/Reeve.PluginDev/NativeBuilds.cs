using System.Text.Json;
using System.Text.Json.Nodes;
using Reeve.PluginPackaging;
using Reeve.PluginPackaging.Declarations;

namespace Reeve.PluginDev;

internal sealed class NativeBuildException(string message) : Exception(message);

internal sealed record NativeBuildDirectory(string RuntimeIdentifier, string Path);

internal static class NativeBuilds
{
    public const string BuildOption = "build";
    public const string DeclarationRequired =
        "The manifest of a native plugin requires a 'declared' section, written by its author: the tool cannot read from a program what it declares.";

    public const string NothingDeclared = "The 'declared' section names no plugin type, no workflow block and no alert subscriber.";
    private const string ManifestName = "reeve-plugin.json";

    public static bool AreDeclaredIn(string manifestPath)
    {
        try
        {
            using var manifest = JsonDocument.Parse(File.ReadAllText(manifestPath));
            return manifest.RootElement.ValueKind == JsonValueKind.Object && manifest.RootElement.TryGetProperty("executable", out _);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    public static IReadOnlyList<NativeBuildDirectory> Of(string[] args)
    {
        var builds = new List<NativeBuildDirectory>();
        foreach (var option in CommandLineArgs.All(args, BuildOption))
        {
            var separator = option.IndexOf('=');
            var runtimeIdentifier = separator < 0 ? option : option[..separator];
            if (separator < 0 || separator == option.Length - 1 || !PluginRuntimeIdentifiers.All.Contains(runtimeIdentifier))
                throw new NativeBuildException(
                    $"--build '{option}' is not <runtime identifier>=<directory> with one of {string.Join(", ", PluginRuntimeIdentifiers.All)}.");
            if (builds.Any(build => build.RuntimeIdentifier == runtimeIdentifier))
                throw new NativeBuildException($"--build names {runtimeIdentifier} twice.");
            var directory = Path.GetFullPath(option[(separator + 1)..]);
            if (!Directory.Exists(directory))
                throw new NativeBuildException($"The directory of the {runtimeIdentifier} build does not exist: {directory}");
            builds.Add(new NativeBuildDirectory(runtimeIdentifier, directory));
        }
        return [.. builds.OrderBy(build => build.RuntimeIdentifier, StringComparer.Ordinal)];
    }

    public static IReadOnlyList<PluginBuildFile> CheckedFiles(NativeBuildDirectory build, string executable, PythonRequirement? python)
    {
        IReadOnlyList<PluginBuildFile> files;
        try { files = PluginBuildDigest.Files(build.Path); }
        catch (PluginBuildDigestException ex)
        {
            throw new NativeBuildException($"The {build.RuntimeIdentifier} build: {ex.Message}");
        }
        if (files.FirstOrDefault(file => PluginReleaseFiles.IsDebugSymbols(file.RelativePath)) is { } symbols)
            throw new NativeBuildException(
                $"The {build.RuntimeIdentifier} build contains '{symbols.RelativePath}'. The host leaves *.pdb files out, so the signature would not match; remove the file.");
        if (files.FirstOrDefault(file => Path.GetFileName(file.RelativePath).Equals(ManifestName, StringComparison.OrdinalIgnoreCase)) is { } manifest)
            throw new NativeBuildException(
                $"The {build.RuntimeIdentifier} build contains '{manifest.RelativePath}'. The host refuses a manifest inside a build; remove the file.");
        var problem = NativeBuildCheck.Refusal(files, executable, build.RuntimeIdentifier)
            ?? (python is null ? null : PythonBuildCheck.Refusal(files, python, build.RuntimeIdentifier));
        return problem is { } refusal
            ? throw new NativeBuildException(refusal)
            : files;
    }

    public static IReadOnlyList<PluginBuildFile> SourceFiles(NativeBuildDirectory build, string executable, PythonRequirement? python)
    {
        var files = CheckedFiles(build, executable, python);
        return files.Any(file => file.RelativePath == NativePluginFile.FileName)
            ? throw new NativeBuildException($"The {build.RuntimeIdentifier} build contains '{NativePluginFile.FileName}', which pack writes. Remove the file.")
            : files;
    }

    public static void RefuseOverlap(IReadOnlyList<NativeBuildDirectory> builds, string output, string? keyPath)
    {
        var resolvedOutput = ResolvedPath.Of(output);
        var resolvedKey = keyPath is null ? null : ResolvedPath.Of(keyPath);
        foreach (var build in builds)
        {
            var directory = ResolvedPath.Of(build.Path);
            if (ResolvedPath.Holds(directory, resolvedOutput) || ResolvedPath.Holds(resolvedOutput, directory))
                throw new NativeBuildException(
                    $"The output directory {output} and the {build.RuntimeIdentifier} build {build.Path} are the same directory or one holds the other: "
                    + "pack would take its own output for a part of the plugin or delete the build. Pass directories beside each other.");
            if (resolvedKey is not null && ResolvedPath.Holds(directory, resolvedKey))
                throw new NativeBuildException(
                    $"The signing key {keyPath} lies in the {build.RuntimeIdentifier} build {build.Path} and would become a part of the package. Keep it outside.");
        }
    }

    public static PluginDeclaration Declaration(JsonObject manifest, string pluginTypeId)
    {
        using var document = JsonDocument.Parse(manifest.ToJsonString());
        var reading = ManifestDeclarationReader.Read(document.RootElement, pluginTypeId);
        var declaration = reading.Declaration ?? throw new NativeBuildException(
            reading.Problem is { } problem ? $"{PluginManifestReasons.InvalidDeclaration}: {problem}" : DeclarationRequired);
        return DeclaresNothing(declaration)
            ? throw new NativeBuildException($"{PluginManifestReasons.InvalidDeclaration}: {NothingDeclared}")
            : declaration;
    }

    public static PythonRequirement? Python(JsonObject manifest, SemVer floor)
    {
        PythonRequirement? python;
        try { python = PythonRequirement.Read(JsonElement.Parse(manifest.ToJsonString())); }
        catch (PluginManifestException ex) { throw new NativeBuildException($"{ex.Reason}: {ex.Message}"); }
        return python is not null && PythonBuildCheck.FloorRefusal(floor) is { } refusal
            ? throw new NativeBuildException(refusal)
            : python;
    }

    public static bool DeclaresNothing(PluginDeclaration declaration) =>
        declaration is { Factory: null, Parts: { Blocks.Count: 0, AlertSubscribers.Count: 0 } };

    public static void Stage(NativeBuildDirectory build, string target, NativePluginFile description)
    {
        foreach (var file in SourceFiles(build, description.Executable, description.Python))
        {
            var copy = Path.Combine(target, file.RelativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(file.FullPath, copy);
        }
        description.WriteTo(target);
    }
}
