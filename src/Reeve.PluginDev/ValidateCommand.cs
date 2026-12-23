using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Reeve.PluginDev.Declare;
using Reeve.PluginDev.Preflight;
using Reeve.PluginPackaging;
using Reeve.PluginPackaging.Declarations;
using Reeve.PluginPackaging.Versioning;

namespace Reeve.PluginDev;

public static class ValidateCommand
{
    private const string PreflightRejected = "Pre-flight rejected: {Code} — {Details}";

    public static string DefaultSdkVersion => ToolSdkVersion.Current
        ?? throw new InvalidOperationException("This reeve-plugindev carries a Reeve.PluginAbstractions without a version.");

    public static async Task<int> RunAsync(string[] args, ILogger log, ILoggerFactory loggerFactory)
        => await RunAsync(args, log, loggerFactory, Environment.Version.Major);

    public static async Task<int> RunAsync(
        string[] args, ILogger log, ILoggerFactory loggerFactory, int runtimeMajor)
    {
        var parsed = CommandLineArgs.Parse(args);
        if (parsed.ContainsKey("host-version"))
        {
            log.LogError("--host-version is no longer accepted; pass --sdk-version.");
            return 2;
        }
        var manifestPath = Path.GetFullPath(parsed.Require("manifest"));
        var sdkVersion = parsed.GetValueOrDefault("sdk-version") ?? DefaultSdkVersion;

        if (!File.Exists(manifestPath))
        {
            log.LogError("Manifest not found: {Path}", manifestPath);
            return 2;
        }
        if (parsed.ContainsKey(NativeBuilds.BuildOption) || NativeBuilds.AreDeclaredIn(manifestPath))
            return await RunNativeAsync(args, log, manifestPath, sdkVersion);
        var dllPath = Path.GetFullPath(parsed.Require("dll"));
        if (!File.Exists(dllPath))
        {
            log.LogError("DLL not found: {Path}", dllPath);
            return 2;
        }

        if (!SemVer.TryParse(sdkVersion, out var providedSdk))
        {
            return Reject(log, SdkVersionInvalid(sdkVersion));
        }

        if (ManifestSizeRefusal(await File.ReadAllTextAsync(manifestPath)) is { } tooLarge)
            return Reject(log, tooLarge);

        PreflightManifest manifest;
        try
        {
            var read = await ReadPreflightManifestAsync(manifestPath, dllPath, runtimeMajor, providedSdk);
            if (read.Refusal is { } refusal)
                return Reject(log, refusal);
            manifest = read.Manifest!;
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Failed to parse manifest: {Path}", manifestPath);
            return 1;
        }

        if (PluginTypeIdRefusal(manifest.PluginTypeId) is { } typeIdRefusal)
            return Reject(log, typeIdRefusal);

        var (refusedByInstaller, document, isSource) = await InstallerRefusalAsync(manifestPath, dllPath);
        if (refusedByInstaller is not null)
            return Reject(log, refusedByInstaller);

        var validator = new PluginPreflightValidator(loggerFactory.CreateLogger<PluginPreflightValidator>(), runtimeMajor);
        var result = await validator.ValidateAsync(dllPath, manifest, sdkVersion, CancellationToken.None);

        switch (result)
        {
            case PreflightValidationResult.Success:
                return await JudgeDeclarationAsync(log, dllPath, manifest, document!, isSource, parsed.ContainsKey("metadata-only"));
            case PreflightValidationResult.Failure f:
                return Reject(log, f.Reason);
            default:
                await Console.Error.WriteLineAsync($"Unexpected validation result: {result.GetType().Name}");
                return 1;
        }
    }

    private static async Task<int> RunNativeAsync(string[] args, ILogger log, string manifestPath, string sdkVersion)
    {
        if (!NativeBuilds.AreDeclaredIn(manifestPath))
        {
            log.LogError("--build is for a native plugin, whose manifest names an 'executable'. Pass --dll for a .NET plugin.");
            return 2;
        }
        IReadOnlyList<NativeBuildDirectory> builds;
        try { builds = NativeBuilds.Of(args); }
        catch (NativeBuildException ex)
        {
            log.LogError("{Problem}", ex.Message);
            return 2;
        }
        if (builds.Count == 0)
            throw new MissingArgumentException(NativeBuilds.BuildOption);
        if (!SemVer.TryParse(sdkVersion, out var providedSdk))
            return Reject(log, SdkVersionInvalid(sdkVersion));

        var manifestJson = await File.ReadAllTextAsync(manifestPath);
        if (ManifestSizeRefusal(manifestJson) is { } tooLarge)
            return Reject(log, tooLarge);
        var pluginTypeId = JsonNode.Parse(manifestJson)!["pluginTypeId"] is JsonValue value && value.TryGetValue<string>(out var id) ? id : "";
        if ((PluginTypeIdRefusal(pluginTypeId) ?? NativeValidation.Refusal(manifestJson, builds, providedSdk)) is { } refusal)
            return Reject(log, refusal);
        return Accept(log);
    }

    private static int Accept(ILogger log)
    {
        log.LogInformation("Pre-flight OK.");
        Console.WriteLine("{\"status\":\"ok\"}");
        return 0;
    }

    private static PreflightValidationFailure SdkVersionInvalid(string sdkVersion) =>
        new(PreflightValidationFailure.Codes.SdkVersionInvalid, new[] { $"The SDK version '{sdkVersion}' is not a version." });

    private static PreflightValidationFailure? ManifestSizeRefusal(string manifestJson)
    {
        try
        {
            PluginManifestLimits.Refuse(manifestJson);
            return null;
        }
        catch (PluginManifestException ex)
        {
            return new PreflightValidationFailure(ex.Reason, new[] { ex.Message });
        }
    }

    private static int Reject(ILogger log, PreflightValidationFailure failure)
    {
        log.LogWarning(PreflightRejected, failure.Code, string.Join("; ", failure.Details));
        Console.WriteLine(JsonSerializer.Serialize(failure));
        return 3;
    }

    private readonly record struct ManifestRead(PreflightManifest? Manifest, PreflightValidationFailure? Refusal);

    private static async Task<ManifestRead> ReadPreflightManifestAsync(string manifestPath, string dllPath, int runtimeMajor, SemVer providedSdk)
    {
        await using var stream = File.OpenRead(manifestPath);
        using var doc = await JsonDocument.ParseAsync(stream);
        var root = doc.RootElement;
        var choice = NativeBuildChoice.Of(root, runtimeMajor, providedSdk);
        if (choice.Refusal is { } selectionRefusal)
            return new ManifestRead(null, SelectionRefusal(choice, selectionRefusal, runtimeMajor));
        if (choice.Build is { FrameworkMajor: { } selectedMajor } chosen
            && PluginTargetFrameworkReader.Read(dllPath)?.Major != selectedMajor)
        {
            return new ManifestRead(null, new PreflightValidationFailure(
                "dll_is_not_the_selected_build",
                new[] { $"The build this tool selects is {chosen.TargetFramework}; --dll is not a {chosen.TargetFramework} assembly. Validate the selected build's DLL." }));
        }
        var depsPath = Path.ChangeExtension(dllPath, ".deps.json");
        SemVer? builtAgainst = null;
        if (choice.Build is { TargetFramework: not null } && File.Exists(depsPath))
        {
            try
            {
                using var deps = JsonDocument.Parse(await File.ReadAllTextAsync(depsPath));
                builtAgainst = SdkCompatibility.BuiltAgainst(deps.RootElement);
            }
            catch (JsonException)
            {
                return new ManifestRead(null, new PreflightValidationFailure(
                    PreflightValidationFailure.Codes.DepsUnreadable, new[] { $"'{depsPath}' is not valid JSON. Build the plugin again." }));
            }
        }
        if (choice.Build is { TargetFramework: not null, SdkFloor: { } builtFloor }
            && builtAgainst is { } compiledWith
            && SdkCompatibility.JudgeFloorBound(builtFloor, compiledWith) is { IsCompatible: false } belowBuild)
        {
            return new ManifestRead(null, new PreflightValidationFailure(belowBuild.ReasonCode!, new[] { belowBuild.Message! }));
        }
        return new ManifestRead(PreflightManifestOf(root, choice), null);
    }

    private static PreflightValidationFailure SelectionRefusal(NativeBuildChoice choice, PluginBuildRefusal refusal, int runtimeMajor) =>
        refusal switch
        {
            PluginBuildRefusal.TargetFrameworkUnsupported => new PreflightValidationFailure(
                "target_framework_unsupported",
                new[] { $"Plugin requires .NET {choice.RequiredRuntimeMajor}; this tool runs on .NET {runtimeMajor}." }),
            PluginBuildRefusal.SdkIncompatible => new PreflightValidationFailure(
                choice.Verdict!.ReasonCode!, new[] { choice.Verdict.Message! }),
            _ => new PreflightValidationFailure(
                "invalid_manifest", choice.Detail is { } detail ? new[] { detail } : NativeEntryUnselectableDetails),
        };

    private static PreflightManifest PreflightManifestOf(JsonElement root, NativeBuildChoice choice)
    {
        var typeId = root.TryGetProperty("pluginTypeId", out var t) ? (t.GetString() ?? "") : "";
        var min = choice.Build is { TargetFramework: not null } selectedBuild
            ? selectedBuild.SdkFloor
            : NativeBuildChoice.LowestFloorOf(root);
        var caps = new List<string>();
        if (root.TryGetProperty("capabilities", out var capsEl) && capsEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var c in capsEl.EnumerateArray())
            {
                if (c.ValueKind == JsonValueKind.String) caps.Add(c.GetString() ?? "");
            }
        }
        return new PreflightManifest(typeId, caps, min);
    }

    private static PreflightValidationFailure? PluginTypeIdRefusal(string pluginTypeId)
    {
        if (PluginTypeIdRule.IsPadded(pluginTypeId))
        {
            return new PreflightValidationFailure(
                PreflightValidationFailure.Codes.PaddedTypeId,
                new[] { $"pluginTypeId '{pluginTypeId}' has leading or trailing whitespace; the host stores it trimmed and refuses the install." });
        }

        if (PluginTypeIdRule.IsUnroutable(pluginTypeId))
        {
            return new PreflightValidationFailure(
                PreflightValidationFailure.Codes.UnroutableTypeId,
                new[] { $"pluginTypeId '{pluginTypeId}' contains '/'; every per-type route under api/plugins binds a single path segment, so the host refuses the install." });
        }

        if (PluginTypeIdRule.ClaimsReservedStorageNamespace(pluginTypeId))
        {
            return new PreflightValidationFailure(
                PreflightValidationFailure.Codes.ReservedStorageNamespace,
                new[] { $"pluginTypeId '{pluginTypeId}' contains ':' or is a dot segment; the type id is the plugin's object-storage namespace and ':' is reserved for the host's own namespaces, so the host refuses the install." });
        }

        return null;
    }

    private static async Task<int> JudgeDeclarationAsync(
        ILogger log, string dllPath, PreflightManifest manifest, PluginManifestDocument document, bool isSource, bool metadataOnly)
    {
        var sourceWithoutDeclaration = isSource && document.Declared is null && document.DeclaredProblem is null;
        if (sourceWithoutDeclaration)
        {
            await Console.Error.WriteLineAsync(
                "The manifest has no declared section. pack or the build writes it, and a host refuses a release without it.");
        }
        else if (DeclarationJudgement(document) is { } refusedByInstall)
        {
            return RejectDeclaration(log, refusedByInstall);
        }

        if (!metadataOnly && DeclarationRefusal(dllPath, manifest.PluginTypeId, document.Declared) is { } refusedByDeclaration)
            return RejectDeclaration(log, refusedByDeclaration);

        return Accept(log);
    }

    private static int RejectDeclaration(ILogger log, PreflightValidationFailure failure)
    {
        log.LogWarning("Declaration rejected: {Code} — {Details}", failure.Code, string.Join("; ", failure.Details));
        Console.WriteLine(JsonSerializer.Serialize(failure));
        return 3;
    }

    internal const string DeclarationMismatch = "declaration_mismatch";
    internal const string DeclarationFailed = "declaration_failed";
    private static readonly string[] NativeEntryUnselectableDetails = new[] { "The plugin manifest cannot select a native entry." };

    private static PreflightValidationFailure? DeclarationJudgement(PluginManifestDocument document)
    {
        try
        {
            PluginManifestReader.RefuseDeclarationProblem(document);
            return null;
        }
        catch (PluginManifestException ex)
        {
            return new PreflightValidationFailure(ex.Reason, new[] { ex.Message });
        }
    }

    private static PreflightValidationFailure? DeclarationRefusal(string dllPath, string pluginTypeId, PluginDeclaration? declared)
    {
        PluginDeclaration described;
        try
        {
            described = BuildDeclaration.Describe(dllPath, pluginTypeId, HostClosure.OfThisProcess());
        }
        catch (DeclareException ex)
        {
            return new PreflightValidationFailure(DeclarationFailed, new[] { ex.Message });
        }

        return declared is not null && PluginDeclarations.FirstDifference(described, declared) is { } path
            ? new PreflightValidationFailure(
                DeclarationMismatch, new[] { $"The manifest's declaration differs from the code at {path}. Pack the plugin again." })
            : null;
    }

    internal const string SourceSha256Placeholder = "REPLACED_BY_CI";

    private static bool IsSourceManifest(JsonObject manifest) =>
        !manifest.ContainsKey("builds") && manifest["sha256"] is JsonValue placeholder
            && placeholder.TryGetValue<string>(out var value) && value == SourceSha256Placeholder;

    private static async Task<(PreflightValidationFailure? Refusal, PluginManifestDocument? Document, bool IsSource)> InstallerRefusalAsync(string manifestPath, string dllPath)
    {
        var manifest = JsonNode.Parse(await File.ReadAllTextAsync(manifestPath))!.AsObject();
        var isSource = IsSourceManifest(manifest);
        if (isSource)
        {
            manifest["sha256"] = Convert.ToHexStringLower(SHA256.HashData(await File.ReadAllBytesAsync(dllPath)));
        }

        try
        {
            return (null, PluginManifestReader.Read(manifest.ToJsonString(), section => Reeve.PluginDeployment.PluginDeploymentRule.Refuse(section, out _)), isSource);
        }
        catch (PluginManifestException ex)
        {
            return (new PreflightValidationFailure(ex.Reason, new[] { ex.Message }), null, isSource);
        }
    }
}
