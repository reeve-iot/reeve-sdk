using System.Text.Json;
using System.Text.RegularExpressions;

namespace Reeve.PluginPackaging;

public sealed record PluginBuildDeclaration(
    string? TargetFramework, string? Sha256, string? Signature, SemVer? SdkFloor)
{
    public int? FrameworkMajor => TargetFramework is null ? null : PluginBuildsReader.FrameworkMajor(TargetFramework);
}

public sealed record PluginBuildsReading(
    IReadOnlyList<PluginBuildDeclaration> Builds, bool IsList, string? InvalidDetail)
{
    public static PluginBuildsReading Unreadable { get; } = new([], false, null);
}

public static partial class PluginBuildsReader
{
    private const string Sha256Field = "sha256";
    private const string SignatureField = "signature";

    private static readonly string[] TopLevelBuildFields =
        [Sha256Field, SignatureField, "minSdkVersion", "minBackendVersion", "compatibility"];
    private static readonly string[] BuildFields = ["targetFramework", Sha256Field, SignatureField, "manifestSha256", "minSdkVersion", "minBackendVersion"];

    [GeneratedRegex(@"^net([1-9][0-9]{0,2})\.0$")]
    private static partial Regex FrameworkName();

    [GeneratedRegex(@"^[0-9a-f]{64}$")]
    private static partial Regex Hex64();

    public static int FrameworkMajor(string framework) =>
        FrameworkName().Match(framework) is { Success: true } match ? int.Parse(match.Groups[1].Value) : 0;

    public static string NormalizeSha256(string value)
    {
        var trimmed = value.Trim();
        if (trimmed.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
            trimmed = trimmed["sha256:".Length..];
        return trimmed.ToLowerInvariant();
    }

    public static PluginBuildsReading Read(string? manifestJson)
    {
        if (string.IsNullOrWhiteSpace(manifestJson))
            return PluginBuildsReading.Unreadable;
        JsonDocument document;
        try { document = JsonDocument.Parse(manifestJson); }
        catch (JsonException) { return PluginBuildsReading.Unreadable; }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return PluginBuildsReading.Unreadable;
            var isWasm = root.TryGetProperty("loader", out var loader) && loader.ValueKind == JsonValueKind.String
                && string.Equals(loader.GetString()?.Trim(), "wasm", StringComparison.OrdinalIgnoreCase);
            if (!root.TryGetProperty("builds", out var builds))
                return ReadFlat(root);
            if (isWasm)
                return Invalid("'builds' is not allowed on a WebAssembly manifest.");
            return ReadList(root, builds);
        }
    }

    private static PluginBuildsReading ReadFlat(JsonElement root)
    {
        var sha = root.TryGetProperty(Sha256Field, out var s) && s.ValueKind == JsonValueKind.String ? s.GetString() : null;
        var signature = root.TryGetProperty(SignatureField, out var g) && g.ValueKind == JsonValueKind.String ? g.GetString() : null;
        var floor = ReadFloor(root, "The manifest", out var floorError);
        if (floorError is not null)
            return Invalid(floorError, isList: false);
        return new PluginBuildsReading(
            [new PluginBuildDeclaration(null, sha is null ? null : NormalizeSha256(sha), signature, floor)],
            IsList: false, null);
    }

    private static PluginBuildsReading ReadList(JsonElement root, JsonElement builds)
    {
        if (ListShapeError(root, builds) is { } shapeError)
            return Invalid(shapeError);

        var result = new List<PluginBuildDeclaration>();
        var frameworks = new HashSet<string>(StringComparer.Ordinal);
        foreach (var element in builds.EnumerateArray())
        {
            if (ReadBuild(element, frameworks, out var error) is not { } build)
                return Invalid(error!);
            result.Add(build);
        }

        if (result.Any(b => b.Signature is null) && result.Any(b => b.Signature is not null))
            return Invalid("Some builds are signed and others are not; sign every build or none.");
        return new PluginBuildsReading(result, IsList: true, null);
    }

    private static string? ListShapeError(JsonElement root, JsonElement builds)
    {
        foreach (var property in root.EnumerateObject())
            if (TopLevelBuildFields.Contains(property.Name, StringComparer.OrdinalIgnoreCase))
                return $"'builds' cannot be declared beside the top-level '{property.Name}'; it belongs to each build.";
        if (builds.ValueKind != JsonValueKind.Array)
            return "'builds' must be an array.";
        if (builds.GetArrayLength() == 0)
            return "'builds' must declare at least one build.";
        return null;
    }

    private static PluginBuildDeclaration? ReadBuild(JsonElement element, HashSet<string> frameworks, out string? error)
    {
        error = BuildShapeError(element);
        if (error is not null)
            return null;
        var framework = ReadFramework(element, frameworks, out error);
        return framework is null ? null : ReadBuildDetails(element, framework, out error);
    }

    private static string? BuildShapeError(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object)
            return "Each build must be an object.";
        foreach (var property in element.EnumerateObject())
            if (!BuildFields.Contains(property.Name, StringComparer.Ordinal))
                return $"A build declares the unknown field '{property.Name}'.";
        return null;
    }

    private static string? ReadFramework(JsonElement element, HashSet<string> frameworks, out string? error)
    {
        error = null;
        var framework = Text(element, "targetFramework", out var frameworkError);
        if (frameworkError is not null || framework is null)
            error = "Each build requires a string 'targetFramework'.";
        else if (!FrameworkName().IsMatch(framework))
            error = $"targetFramework '{framework}' is not of the form netN.0 with N below 1000.";
        else if (!frameworks.Add(framework))
            error = $"Two builds declare targetFramework '{framework}'.";
        return error is null ? framework : null;
    }

    private static PluginBuildDeclaration? ReadBuildDetails(JsonElement element, string framework, out string? error)
    {
        error = null;
        var sha = Text(element, Sha256Field, out var shaError);
        if (shaError is not null || sha is null || !Hex64().IsMatch(NormalizeSha256(sha)))
        {
            error = $"Build {framework} requires a 'sha256' of 64 hex characters.";
            return null;
        }

        var signature = Text(element, SignatureField, out var signatureError);
        if (signatureError is not null)
        {
            error = $"Build {framework} has a 'signature' that is not a string.";
            return null;
        }

        if (signature is not null
            && PluginManifestSignatureRules.ValidateSignatureFields(signature, null) is { Count: > 0 } signatureErrors)
        {
            error = $"Build {framework} has an invalid 'signature': {string.Join("; ", signatureErrors)}";
            return null;
        }

        var manifestSha = Text(element, PluginManifestDigest.DeclaredDigestMember, out var manifestShaError);
        if (manifestShaError is not null || manifestSha is not null && !Hex64().IsMatch(manifestSha))
        {
            error = $"Build {framework} has a '{PluginManifestDigest.DeclaredDigestMember}' that is not 64 lowercase hex characters.";
            return null;
        }

        var floor = ReadFloor(element, $"Build {framework}", out error);
        if (error is not null)
            return null;

        return new PluginBuildDeclaration(
            framework, NormalizeSha256(sha), string.IsNullOrWhiteSpace(signature) ? null : signature, floor);
    }

    public static SemVer? LowestFloor(IReadOnlyList<PluginBuildDeclaration> builds)
    {
        SemVer? lowest = null;
        foreach (var build in builds)
        {
            if (build.SdkFloor is not { } floor)
                return null;
            if (lowest is null || floor < lowest.Value)
                lowest = floor;
        }
        return lowest;
    }

    private static SemVer? ReadFloor(JsonElement element, string subject, out string? error)
    {
        error = null;
        if (!element.TryGetProperty("minSdkVersion", out var declared))
            return null;
        if (element.TryGetProperty("minBackendVersion", out _))
        {
            error = $"{subject} declares both 'minSdkVersion' and 'minBackendVersion'. 'minBackendVersion' is the name from before the SDK split; remove it and keep 'minSdkVersion'.";
            return null;
        }
        if (element.TryGetProperty("compatibility", out _))
        {
            error = $"{subject} declares a 'compatibility' block beside 'minSdkVersion'. A plugin carries no application version range; remove the block and keep 'minSdkVersion'.";
            return null;
        }
        if (declared.ValueKind != JsonValueKind.String || !SemVer.TryParse(declared.GetString(), out var floor))
        {
            error = $"{subject} has a 'minSdkVersion' that is not a version.";
            return null;
        }
        return floor;
    }

    private static string? Text(JsonElement element, string name, out string? error)
    {
        error = null;
        if (!element.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null)
            return null;
        if (value.ValueKind == JsonValueKind.String)
            return value.GetString();
        error = name;
        return null;
    }

    private static PluginBuildsReading Invalid(string detail, bool isList = true) => new([], isList, detail);
}
