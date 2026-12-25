using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Reeve.PluginDev.Preflight;
using Reeve.PluginPackaging;
using Reeve.PluginPackaging.Hosts;

namespace Reeve.PluginDev;

internal static class NativeValidation
{
    public static PreflightValidationFailure? Refusal(string manifestJson, IReadOnlyList<NativeBuildDirectory> builds, SemVer providedSdk)
    {
        var manifest = JsonNode.Parse(manifestJson)!.AsObject();
        var isSource = !manifest.ContainsKey("builds");
        PluginManifestDocument document;
        try
        {
            if (isSource) StandInBuilds(manifest, builds);
            document = PluginManifestReader.Read(
                manifest.ToJsonString(), section => Reeve.PluginDeployment.PluginDeploymentRule.Refuse(section, out _));
            if (isSource && document is { Declared: null, DeclaredProblem: null })
                return new PreflightValidationFailure(PluginManifestReasons.DeclarationMissing, [NativeBuilds.DeclarationRequired]);
            PluginManifestReader.RefuseDeclarationProblem(document);
        }
        catch (PluginManifestException ex)
        {
            return new PreflightValidationFailure(ex.Reason, [ex.Message]);
        }

        if (NativeBuilds.DeclaresNothing(document.Declared!))
            return new PreflightValidationFailure(PluginManifestReasons.InvalidDeclaration, [NativeBuilds.NothingDeclared]);
        if (PluginConfigHostToken.AnyIn(document.Permissions.Hosts)
            && PluginConfigHostToken.DeclaredFaults(document.Declared!.Factory, document.PluginTypeId, document.Permissions.Hosts) is { Count: > 0 } faults)
            return new PreflightValidationFailure(PluginManifestReasons.InvalidManifest, [.. faults.Select(fault => $"{fault.Code}: {fault.Message}")]);

        if (SdkRefusal(document, providedSdk) is { } sdkRefusal) return sdkRefusal;

        try
        {
            foreach (var build in builds)
            {
                if (isSource) NativeBuilds.SourceFiles(build, document.Executable!, document.Python);
                else CheckPackedBuild(document, build);
            }
            return null;
        }
        catch (NativeBuildException ex)
        {
            return new PreflightValidationFailure(PreflightValidationFailure.Codes.NativeBuildInvalid, [ex.Message]);
        }
    }

    private static PreflightValidationFailure? SdkRefusal(PluginManifestDocument document, SemVer providedSdk)
    {
        var builds = document.Builds!;
        foreach (var build in builds)
            if (SdkCompatibility.JudgeBuild(providedSdk, build) is { IsCompatible: false } verdict)
                return new PreflightValidationFailure(verdict.ReasonCode!, [verdict.Message!]);

        if (document.Python is not null
            && builds.Select(build => PythonBuildCheck.FloorRefusal(build.SdkFloor!.Value)).FirstOrDefault(text => text is not null) is { } floorRefusal)
            return new PreflightValidationFailure(PluginManifestReasons.InvalidManifest, [floorRefusal]);
        return null;
    }

    private static void CheckPackedBuild(PluginManifestDocument document, NativeBuildDirectory build)
    {
        var declared = document.Builds!.FirstOrDefault(candidate => candidate.RuntimeIdentifier == build.RuntimeIdentifier)
            ?? throw new NativeBuildException($"The manifest declares no {build.RuntimeIdentifier} build.");
        NativeBuilds.CheckedFiles(build, document.Executable!, document.Python);
        if (declared.Sha256 != Sha256(Path.Combine(build.Path, document.Executable!)))
            throw new NativeBuildException(
                $"The executable '{document.Executable}' is not the one the manifest declares for {build.RuntimeIdentifier}: its SHA-256 differs.");
        CheckDescription(document, build);
    }

    private static void CheckDescription(PluginManifestDocument document, NativeBuildDirectory build)
    {
        if (!NativePluginFile.IsIn(build.Path))
            throw new NativeBuildException($"The {build.RuntimeIdentifier} build has no '{NativePluginFile.FileName}'. Pack the plugin again.");
        NativePluginFile description;
        try { description = NativePluginFile.ReadFrom(build.Path); }
        catch (PluginManifestException ex)
        {
            throw new NativeBuildException($"The {build.RuntimeIdentifier} build: {ex.Message}");
        }
        if (description.FirstDifference(document) is { } difference)
            throw new NativeBuildException(
                $"The '{NativePluginFile.FileName}' of the {build.RuntimeIdentifier} build differs from the manifest at {difference}. Pack the plugin again.");
    }

    private static void StandInBuilds(JsonObject manifest, IReadOnlyList<NativeBuildDirectory> builds)
    {
        var floor = manifest["minSdkVersion"]?.DeepClone();
        manifest.Remove("minSdkVersion");
        manifest.Remove("sha256");
        var executable = manifest["executable"] is JsonValue value && value.TryGetValue<string>(out var name) ? name : "";
        manifest["builds"] = new JsonArray([.. builds.Select(build =>
        {
            var path = Path.Combine(build.Path, executable);
            var entry = new JsonObject
            {
                ["runtimeIdentifier"] = build.RuntimeIdentifier,
                ["sha256"] = File.Exists(path) ? Sha256(path) : new string('0', 64),
            };
            if (floor is not null) entry["minSdkVersion"] = floor.DeepClone();
            return entry;
        })]);
    }

    public static string Sha256(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }
}
