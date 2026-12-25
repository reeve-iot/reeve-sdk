using System.Text.Json;
using System.Text.RegularExpressions;
using Reeve.PluginAbstractions;
using Reeve.PluginPackaging.Declarations;
using Reeve.PluginPackaging.Hosts;

namespace Reeve.PluginPackaging;

public static partial class PluginManifestReader
{
    private const int MaxPermissionEntries = 64;

    [GeneratedRegex(@"^[A-Za-z0-9._-]+\.dll$")]
    private static partial Regex DllAssetNameRegex { get; }

    [GeneratedRegex(@"^[A-Za-z0-9_-][A-Za-z0-9._-]*\z")]
    private static partial Regex ExecutableRegex { get; }

    internal static bool IsExecutableName(string name) => ExecutableRegex.IsMatch(name);

    [GeneratedRegex("^[a-f0-9]{64}$")]
    private static partial Regex Sha256Regex { get; }

    public static PluginManifestDocument Read(string json, Func<JsonElement, string?> refuseDeployment)
    {
        ArgumentNullException.ThrowIfNull(refuseDeployment);

        if (string.IsNullOrWhiteSpace(json))
            throw Invalid("Manifest payload is empty.");

        using var doc = ParseDocument(json);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            throw Invalid("Manifest root must be an object.");

        return ReadObject(json, new ManifestFields(root), refuseDeployment);
    }

    private static JsonDocument ParseDocument(string json)
    {
        try { return JsonDocument.Parse(json); }
        catch (JsonException ex) { throw new PluginManifestException(PluginManifestReasons.InvalidManifest, $"Manifest JSON is malformed: {ex.Message}", ex); }
    }

    private readonly record struct ManifestFields(JsonElement Root)
    {
        public string Required(string name)
        {
            if (!Root.TryGetProperty(name, out var el) || el.ValueKind != JsonValueKind.String)
                throw Invalid($"Manifest field '{name}' is required.");
            var v = el.GetString();
            if (string.IsNullOrWhiteSpace(v))
                throw Invalid($"Manifest field '{name}' must not be empty.");
            return v;
        }

        public string? Optional(string name) =>
            Root.TryGetProperty(name, out var el) && el.ValueKind == JsonValueKind.String ? el.GetString() : null;
    }

    private static PluginManifestDocument ReadObject(
        string json, ManifestFields fields, Func<JsonElement, string?> refuseDeployment)
    {
        var root = fields.Root;
        var declaredPluginTypeId = fields.Required("pluginTypeId");
        var pluginTypeIdWasPadded = PluginTypeIdRule.IsPadded(declaredPluginTypeId);
        var pluginTypeId = declaredPluginTypeId.Trim();

        var version = fields.Required("version");
        var displayName = fields.Required("displayName");

        var buildsReading = PluginBuildsReader.Read(json);
        if (buildsReading.InvalidDetail is { } invalidBuilds)
            throw new PluginManifestException(
                buildsReading.IsList ? PluginManifestReasons.InvalidBuild : PluginManifestReasons.InvalidManifest, invalidBuilds);
        var declaresBuilds = buildsReading.IsList;
        var sha256 = declaresBuilds ? string.Empty : PluginBuildsReader.NormalizeSha256(fields.Required("sha256"));

        var dllAssetName = fields.Optional("dllAssetName");
        var executable = ReadExecutable(root);
        if (executable is null)
            RefuseMissingDllAsset(dllAssetName);
        else
            RefuseContradictingExecutable(root);
        RefuseBuildsOfTheOtherKind(executable is not null, buildsReading);
        var python = PythonRequirement.Read(root);
        if (python is not null && executable is null)
            throw Invalid($"Manifest field '{PythonRequirement.Member}' requires an 'executable': a .NET assembly needs no Python.");

        if (!declaresBuilds && !Sha256Regex.IsMatch(sha256))
            throw new PluginManifestException(PluginManifestReasons.InvalidSha256, $"sha256 '{sha256}' is not 64 lowercase hex characters.");

        var capabilities = ReadCapabilities(root);

        var signature = fields.Optional("signature");
        var signedBy = fields.Optional("signedBy");

        var sigErrors = PluginManifestSignatureRules.ValidateSignatureFields(signature, signedBy);
        if (sigErrors.Count > 0)
            throw Invalid($"Manifest signature validation failed: {string.Join("; ", sigErrors)}");

        var permissions = ParsePermissions(root);
        var deployment = ReadDeployment(root, refuseDeployment);

        var declaration = ManifestDeclarationReader.Read(root, pluginTypeId);

        return new PluginManifestDocument(
            pluginTypeId,
            version,
            displayName,
            dllAssetName,
            sha256,
            capabilities,
            declaresBuilds ? null : buildsReading.Builds[0].SdkFloor,
            signature,
            signedBy,
            permissions,
            deployment,
            pluginTypeIdWasPadded,
            declaresBuilds ? buildsReading.Builds : null,
            declaration.Declaration,
            declaration.Problem)
        {
            Executable = executable,
            Python = python,
        };
    }

    private static string? ReadExecutable(JsonElement root)
    {
        if (!root.TryGetProperty("executable", out var value))
            return null;
        if (value.ValueKind != JsonValueKind.String)
            throw Invalid("Manifest field 'executable' must be a string.");
        var executable = value.GetString()!;
        return IsExecutableName(executable)
            ? executable
            : throw new PluginManifestException(PluginManifestReasons.InvalidAssetName,
                $"executable '{executable}' is not a file name of letters, digits, '.', '_' and '-' that does not start with '.'.");
    }

    private static void RefuseContradictingExecutable(JsonElement root)
    {
        if (root.TryGetProperty("dllAssetName", out _))
            throw Invalid("Manifest fields 'executable' and 'dllAssetName' exclude each other: a plugin is either a native program or a .NET assembly.");
        if (root.TryGetProperty("deployment", out _))
            throw Invalid("Manifest field 'deployment' is not supported beside 'executable': a native plugin cannot deploy workloads.");
    }

    private static void RefuseBuildsOfTheOtherKind(bool isNative, PluginBuildsReading builds)
    {
        if (isNative && !builds.IsList)
            throw Invalid("A manifest with an 'executable' requires 'builds'.");
        if (isNative && builds.Builds.Any(build => build.RuntimeIdentifier is null))
            throw new PluginManifestException(PluginManifestReasons.InvalidBuild,
                "A manifest with an 'executable' requires builds with a 'runtimeIdentifier', not a 'targetFramework'.");
        if (!isNative && builds.Builds.Any(build => build.RuntimeIdentifier is not null))
            throw new PluginManifestException(PluginManifestReasons.InvalidBuild,
                "A manifest with a 'dllAssetName' requires builds with a 'targetFramework', not a 'runtimeIdentifier'.");
    }

    private static void RefuseMissingDllAsset(string? dllAssetName)
    {
        if (string.IsNullOrWhiteSpace(dllAssetName))
            throw Invalid("Manifest field 'dllAssetName' is required.");

        if (!DllAssetNameRegex.IsMatch(dllAssetName))
            throw new PluginManifestException(PluginManifestReasons.InvalidAssetName, $"dllAssetName '{dllAssetName}' does not match required pattern '^[A-Za-z0-9._-]+\\.dll$'.");
    }

    private static List<string> ReadCapabilities(JsonElement root)
    {
        var capabilities = new List<string>();
        if (root.TryGetProperty("capabilities", out var capsEl) && capsEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var cap in capsEl.EnumerateArray())
            {
                if (cap.ValueKind == JsonValueKind.String)
                {
                    var s = cap.GetString();
                    if (!string.IsNullOrWhiteSpace(s)) capabilities.Add(s);
                }
            }
        }

        return capabilities;
    }

    private static JsonElement? ReadDeployment(JsonElement root, Func<JsonElement, string?> refuseDeployment)
    {
        if (!root.TryGetProperty("deployment", out var deploymentEl))
            return null;

        if (refuseDeployment(deploymentEl) is { } deploymentRefusal)
            throw Invalid(deploymentRefusal);
        return deploymentEl.Clone();
    }

    private static PluginManifestException Invalid(string message) =>
        new(PluginManifestReasons.InvalidManifest, message);

    private static PluginManifestPermissions ParsePermissions(JsonElement root)
    {
        var codes = new List<string>();
        var required = new List<string>();

        if (root.TryGetProperty("permissions", out var permsEl))
            ReadPermissionEntries(permsEl, codes, required);

        var deviceTypeNames = ParseDeviceTypeNames(root);
        var hosts = ParseHostTokens(root);
        RefuseUnscopedRequests(codes, deviceTypeNames, hosts);

        return new PluginManifestPermissions(codes, required, deviceTypeNames, hosts);
    }

    private static void ReadPermissionEntries(JsonElement permsEl, List<string> codes, List<string> required)
    {
        if (permsEl.ValueKind != JsonValueKind.Array)
            throw Invalid("Manifest field 'permissions' must be an array.");

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var count = 0;
        foreach (var entry in permsEl.EnumerateArray())
        {
            if (++count > MaxPermissionEntries)
                throw Invalid($"Manifest field 'permissions' exceeds the maximum of {MaxPermissionEntries} entries.");

            var code = ReadPermissionCode(entry, out var isRequired);

            if (string.IsNullOrWhiteSpace(code))
                throw Invalid("A 'permissions' entry has a blank code.");

            if (!PluginPermissions.IsKnown(code))
                throw Invalid($"Manifest 'permissions' contains an unknown code '{code}'. Codes are matched case-sensitively against the closed set.");

            if (seen.Add(code))
            {
                codes.Add(code);
                if (isRequired) required.Add(code);
            }
            else if (isRequired && !required.Contains(code))
            {
                required.Add(code);
            }
        }
    }

    private static string? ReadPermissionCode(JsonElement entry, out bool isRequired)
    {
        isRequired = false;
        switch (entry.ValueKind)
        {
            case JsonValueKind.String:
                return entry.GetString();
            case JsonValueKind.Object:
                if (!entry.TryGetProperty("code", out var codeEl) || codeEl.ValueKind != JsonValueKind.String)
                    throw Invalid("Each 'permissions' object entry must have a string 'code'.");
                if (entry.TryGetProperty("required", out var reqEl) && reqEl.ValueKind == JsonValueKind.True)
                    isRequired = true;
                return codeEl.GetString();
            default:
                throw Invalid("Each 'permissions' entry must be a string or a {code, required} object.");
        }
    }

    private static void RefuseUnscopedRequests(
        List<string> codes, IReadOnlyList<string> deviceTypeNames, IReadOnlyList<string> hosts)
    {
        if (deviceTypeNames.Count > 0 && !PluginPermissions.DeclaresDeviceScopedCode(codes))
        {
            var deviceScopedNames = string.Join("' or '", PluginPermissions.DeviceScopedCodes);
            throw Invalid($"Manifest 'deviceTypes' requires a '{deviceScopedNames}' permission.");
        }

        var hasHostScoped = PluginPermissions.DeclaresHostScopedCode(codes);
        var hostScopedNames = string.Join("' or '", PluginPermissions.HostScopedCodes);
        if (hosts.Count > 0 && !hasHostScoped)
            throw Invalid($"Manifest 'hosts' requires the '{hostScopedNames}' permission.");
        if (hasHostScoped && hosts.Count == 0)
            throw Invalid($"Manifest permission '{hostScopedNames}' requires a non-empty 'hosts' list, or the explicit \"*\" token.");
    }

    private static IReadOnlyList<string> ParseDeviceTypeNames(JsonElement root)
    {
        if (!root.TryGetProperty("deviceTypes", out var dtEl))
            return Array.Empty<string>();

        if (dtEl.ValueKind != JsonValueKind.Array)
            throw Invalid("Manifest field 'deviceTypes' must be an array.");

        var names = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var count = 0;
        foreach (var entry in dtEl.EnumerateArray())
        {
            if (++count > MaxPermissionEntries)
                throw Invalid($"Manifest field 'deviceTypes' exceeds the maximum of {MaxPermissionEntries} entries.");

            if (entry.ValueKind != JsonValueKind.String)
                throw Invalid("Each 'deviceTypes' entry must be a string.");

            var token = entry.GetString();
            if (!PluginDeviceTypeScope.TryParseName(token, out var dt))
                throw Invalid($"Manifest 'deviceTypes' contains an unknown or non-name device type '{token}'. Use canonical type NAMES (e.g. Climate), not ordinals.");

            if (dt is Reeve.Contracts.Devices.Canonical.DeviceType.Unknown
                or Reeve.Contracts.Devices.Canonical.DeviceType.Coordinator)
            {
                throw Invalid($"Device type '{dt}' is not scopable and cannot appear in 'deviceTypes'.");
            }

            var canonical = dt.ToString();
            if (seen.Add(canonical)) names.Add(canonical);
        }

        return names;
    }

    private static IReadOnlyList<string> ParseHostTokens(JsonElement root)
    {
        if (!root.TryGetProperty("hosts", out var hostsEl)) return Array.Empty<string>();
        if (hostsEl.ValueKind != JsonValueKind.Array)
            throw Invalid("Manifest field 'hosts' must be an array.");
        var tokens = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var configModes = new Dictionary<string, PluginConfigHostMode>(StringComparer.OrdinalIgnoreCase);
        var sawAnyHostSentinel = false;
        var count = 0;
        foreach (var entry in hostsEl.EnumerateArray())
        {
            if (++count > MaxPermissionEntries)
                throw Invalid($"Manifest field 'hosts' exceeds the maximum of {MaxPermissionEntries} entries.");
            var token = ReadHostToken(entry);
            var isAnyHost = token == PluginHostScope.AnyHostToken;
            if (!isAnyHost && PluginHostTokenRules.Refuse(token, tokens, configModes) is { } refusal)
                throw Invalid(refusal);
            sawAnyHostSentinel |= isAnyHost;
            if (seen.Add(token)) tokens.Add(token);
        }
        if (sawAnyHostSentinel && tokens.Count > 1)
            throw Invalid("Manifest 'hosts' may not mix the \"*\" (any-host) token with specific host patterns.");
        return tokens;
    }

    private static string ReadHostToken(JsonElement entry)
    {
        if (entry.ValueKind != JsonValueKind.String)
            throw Invalid("Each 'hosts' entry must be a string.");
        var token = entry.GetString();
        if (string.IsNullOrWhiteSpace(token))
            throw Invalid("A 'hosts' entry is blank.");
        token = token.Trim();
        if (token.Contains(','))
            throw Invalid($"Manifest 'hosts' entry '{token}' must not contain a comma.");
        return token;
    }

    public static void RefuseDeclarationProblem(PluginManifestDocument manifest)
    {
        if (manifest.DeclaredProblem is { } problem)
            throw new PluginManifestException(PluginManifestReasons.InvalidDeclaration, problem);
        if (manifest.Declared is null)
            throw new PluginManifestException(
                PluginManifestReasons.DeclarationMissing,
                PluginManifestReasons.DeclarationMissingProblem(manifest.PluginTypeId, manifest.Version));
    }
}
