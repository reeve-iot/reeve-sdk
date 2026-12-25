using System.ComponentModel;
using System.Diagnostics;
using System.Formats.Tar;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Reeve.PluginDev.Declare;
using Reeve.PluginPackaging;
using Reeve.PluginPackaging.Declarations;
using Reeve.PluginPackaging.Hosts;

namespace Reeve.PluginDev;

internal sealed class PackException(string message) : Exception(message);

public static partial class PackCommand
{
    public const long DefaultLayerCapBytes = 50L * 1024L * 1024L;
    private const string ManifestFileName = "reeve-plugin.json";
    private const string StagingPrefix = ".pack-staging-";
    public delegate Task<string> ProcessRunner(string file, IEnumerable<string> arguments, string workingDirectory);

    [GeneratedRegex(@"^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)(-[0-9A-Za-z-]+(\.[0-9A-Za-z-]+)*)?(\+[0-9A-Za-z-]+(\.[0-9A-Za-z-]+)*)?$")]
    private static partial Regex StrictSemVer();

    [GeneratedRegex(@"^net[1-9]\d*\.0$")]
    private static partial Regex FrameworkName();

    private sealed record Evaluation(Dictionary<string, string> Properties, Dictionary<string, Version> FrameworkAssemblies);

    private sealed class Workspace
    {
        public string Output { get; set; } = "";
        public string? Staging { get; set; }
        public bool CreatedOutput { get; set; }
    }

    private sealed record PackOptions(string? Project, IReadOnlyList<NativeBuildDirectory> NativeBuilds, string ManifestPath, string Output, string? KeyPath, bool Unsigned, string? SignedBy);

    private sealed record CommittedManifest(JsonObject Manifest, string Version, SemVer Floor, string PluginTypeId, string EntryName);

    private sealed record BuildContext(
        string Project, string Staging, CommittedManifest Committed, HostClosure Host, Microsoft.Extensions.Logging.ILogger Log,
        ProcessRunner? ProcessRunner, bool Signed)
    {
        public string Plugin => Path.GetFileNameWithoutExtension(Committed.EntryName);
    }

    private sealed record BuiltTarget(string Target, JsonObject Build, string? Digest, PluginDeclaration Declaration);

    public static async Task<int> RunAsync(string[] args, Microsoft.Extensions.Logging.ILogger log, ProcessRunner? processRunner = null)
    {
        var parsed = CommandLineArgs.Parse(args);
        var workspace = new Workspace();
        try
        {
            await PackAsync(args, parsed, log, processRunner, workspace);
            return 0;
        }
        catch (Exception ex) when (ex is PackException or ArgumentException or FormatException or JsonException or IOException
            or InvalidOperationException or KeyNotFoundException or CryptographicException or UnauthorizedAccessException or Win32Exception
            or Reeve.PluginPackaging.PluginBuildDigestException or PluginManifestDigestException or DeclareException or NativeBuildException)
        {
            await Console.Error.WriteLineAsync($"pack: {ex.Message}");
            return 1;
        }
        finally
        {
            if (workspace.Staging is not null) TryDelete(workspace.Staging);
            if (workspace.CreatedOutput && Directory.Exists(workspace.Output) && !Directory.EnumerateFileSystemEntries(workspace.Output).Any()) TryDelete(workspace.Output);
        }
    }

    private static async Task PackAsync(
        string[] args, IReadOnlyDictionary<string, string> parsed, Microsoft.Extensions.Logging.ILogger log, ProcessRunner? processRunner, Workspace workspace)
    {
        var options = ReadOptions(args, parsed);
        NativeBuilds.RefuseOverlap(options.NativeBuilds, options.Output, options.KeyPath);
        workspace.Output = options.Output;
        var committed = await ReadCommittedManifestAsync(parsed, options);
        if (options.KeyPath is not null && !File.Exists(options.KeyPath)) throw new PackException($"Signing key file not found: {options.KeyPath}");
        var previousOutput = ClassifyOutput(options.Output, options.ManifestPath);
        var frameworks = options.Project is null ? [] : await ResolveFrameworksAsync(options.Project, processRunner);

        using var signingKey = options.KeyPath is null ? null : ImportPrivateKey(await File.ReadAllTextAsync(options.KeyPath));
        workspace.CreatedOutput = !Directory.Exists(options.Output);
        var staging = Path.Combine(options.Output, StagingPrefix + Guid.NewGuid().ToString("N"));
        workspace.Staging = staging;
        Directory.CreateDirectory(staging);

        var built = options.Project is null
            ? StageNativeBuilds(options.NativeBuilds, staging, committed, signingKey is not null)
            : await BuildFrameworksAsync(
                new BuildContext(options.Project, staging, committed, HostClosure.OfThisProcess(), log, processRunner, signingKey is not null), frameworks);
        var targets = built.Select(build => build.Target).ToArray();

        var declaration = BuildDeclaration.Same([.. built.Select(b => (b.Target, b.Declaration))]);
        var manifestJson = AssembleManifest(committed, options.SignedBy, built, declaration, signingKey);
        var manifestText = manifestJson + Environment.NewLine;
        RefuseManifestTheBackendWouldRefuse(manifestJson, manifestText, declaration);
        var stagedManifest = Path.Combine(staging, ManifestFileName);
        await File.WriteAllTextAsync(stagedManifest, manifestText);
        var stagedTar = Path.Combine(staging, "layer.tar");
        await WriteLayerTarAsync(staging, targets, options.Project is null ? committed.EntryName : null, stagedManifest, stagedTar);
        var cap = DefaultLayerCapBytes;
        var tarSize = new FileInfo(stagedTar).Length;
        if (tarSize >= cap) throw new PackException($"The plugin layer is {tarSize} bytes and exceeds the {cap} byte extraction cap of the backend.");

        ReplaceOutput(options.Output, staging, previousOutput, targets, stagedManifest, stagedTar);
        log.LogInformation("Packed {BuildCount} build(s) into {Output}", targets.Length, options.Output);
    }

    private static List<BuiltTarget> StageNativeBuilds(
        IReadOnlyList<NativeBuildDirectory> builds, string staging, CommittedManifest committed, bool signed)
    {
        var declaration = NativeBuilds.Declaration(committed.Manifest, committed.PluginTypeId);
        var description = new NativePluginFile(committed.PluginTypeId.Trim(), committed.Version, committed.EntryName, declaration)
        {
            Python = NativeBuilds.Python(committed.Manifest, committed.Floor),
        };
        return [.. builds.Select(build =>
        {
            var directory = Path.Combine(staging, build.RuntimeIdentifier);
            NativeBuilds.Stage(build, directory, description);
            var entry = new JsonObject
            {
                ["runtimeIdentifier"] = build.RuntimeIdentifier,
                ["sha256"] = NativeValidation.Sha256(Path.Combine(directory, committed.EntryName)),
                ["minSdkVersion"] = committed.Floor.ToString(),
            };
            var digest = signed ? Reeve.PluginPackaging.PluginBuildDigest.Compute(directory, committed.EntryName).Digest : null;
            return new BuiltTarget(build.RuntimeIdentifier, entry, digest, declaration);
        })];
    }

    private static async Task<List<BuiltTarget>> BuildFrameworksAsync(BuildContext context, string[] frameworks)
    {
        var built = new List<BuiltTarget>();
        foreach (var framework in frameworks)
            built.Add(await BuildFrameworkAsync(context, framework));
        return built;
    }

    private static PackOptions ReadOptions(string[] args, IReadOnlyDictionary<string, string> parsed)
    {
        var nativeBuilds = NativeBuilds.Of(args);
        if (nativeBuilds.Count > 0 && parsed.ContainsKey("project"))
            throw new PackException("--project publishes a .NET plugin and --build takes the builds of a native plugin; pass one of them.");
        var project = nativeBuilds.Count > 0 ? null : Path.GetFullPath(parsed.Require("project"));
        var manifestPath = Path.GetFullPath(parsed.GetValueOrDefault("manifest")
            ?? Path.Combine(project is null ? "" : Path.GetDirectoryName(project)!, ManifestFileName));
        var output = Path.GetFullPath(parsed.GetValueOrDefault("out") ?? "reeve-plugin-pack");
        var keyPath = parsed.GetValueOrDefault("key");
        var unsigned = parsed.ContainsKey("unsigned");
        if (unsigned && parsed["unsigned"] != "true") throw new PackException("--unsigned is a flag and takes no value.");
        var signedBy = ResolveSignedBy(parsed.GetValueOrDefault("signed-by"));
        RefuseContradictorySigning(unsigned, keyPath, signedBy);
        if (project is not null && !File.Exists(project)) throw new PackException($"Project file not found: {project}");
        if (!File.Exists(manifestPath)) throw new PackException($"Plugin manifest not found: {manifestPath}");
        return new PackOptions(project, nativeBuilds, manifestPath, output, keyPath, unsigned, signedBy);
    }

    private static void RefuseContradictorySigning(bool unsigned, string? keyPath, string? signedBy)
    {
        if (unsigned && keyPath is not null) throw new PackException("--unsigned and --key contradict each other.");
        if (unsigned && signedBy is not null) throw new PackException("--signed-by labels a signature; it cannot be combined with --unsigned.");
        if (!unsigned && keyPath is null)
            throw new PackException("No --key: a release must be signed. Pass --key <pem> --signed-by <label>, or --unsigned to publish without a signature on purpose.");
    }

    private static async Task<CommittedManifest> ReadCommittedManifestAsync(IReadOnlyDictionary<string, string> parsed, PackOptions options)
    {
        var manifest = JsonNode.Parse(await File.ReadAllTextAsync(options.ManifestPath))?.AsObject()
            ?? throw new PackException("The plugin manifest must be a JSON object.");
        if (options.KeyPath is not null && options.SignedBy is null && !HasSignerLabel(manifest))
            throw new PackException("--key needs --signed-by <label> (or a signedBy in the manifest): hosts flag a release whose signer label changed.");
        if (options.Unsigned) await Console.Error.WriteLineAsync("pack: WARNING producing an UNSIGNED release (--unsigned); hosts that require signatures will refuse it.");
        var version = ResolveVersion(parsed.GetValueOrDefault("version")
            ?? ReleaseTagFromEnvironment()
            ?? manifest["version"]?.GetValue<string>());
        if (manifest.ContainsKey("compatibility"))
            throw new PackException("A plugin manifest cannot carry a compatibility block: a plugin names only the Reeve SDK version it needs, in 'minSdkVersion'. Remove the block.");
        var committedFloor = CommittedFloor(manifest);
        var pluginTypeId = RequiredString(manifest, "pluginTypeId");
        if (manifest.ContainsKey("executable") != options.Project is null)
            throw new PackException(options.Project is null
                ? "--build is for a native plugin, whose manifest names an 'executable'. Pack a .NET plugin with --project <plugin.csproj>."
                : "The manifest names an 'executable'. Pack a native plugin with --build <runtime identifier>=<directory>.");
        var entryField = options.Project is null ? "executable" : "dllAssetName";
        var entryName = RequiredString(manifest, entryField);
        if (entryName != Path.GetFileName(entryName))
            throw new PackException($"{entryField} must be a file name without directory components.");
        return new CommittedManifest(manifest, version, committedFloor, pluginTypeId, entryName);
    }

    private static bool HasSignerLabel(JsonObject manifest) =>
        manifest["signedBy"] is JsonValue label && label.TryGetValue<string>(out var committed) && !string.IsNullOrWhiteSpace(committed);

    private static async Task<string[]> ResolveFrameworksAsync(string project, ProcessRunner? processRunner)
    {
        var evaluated = (await EvaluateAsync(project, null, processRunner)).Properties;
        var tfmsValue = evaluated.GetValueOrDefault("TargetFrameworks");
        var frameworks = (string.IsNullOrWhiteSpace(tfmsValue)
                ? evaluated.GetValueOrDefault("TargetFramework")
                : tfmsValue)
            ?.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            ?? [];
        if (frameworks.Length == 0) throw new PackException("The project has no evaluated TargetFrameworks or TargetFramework.");
        if (frameworks.Distinct(StringComparer.Ordinal).Count() != frameworks.Length)
            throw new PackException("The evaluated target framework list contains duplicates.");
        foreach (var framework in frameworks)
            if (!FrameworkName().IsMatch(framework)) throw new PackException($"Unsupported target framework '{framework}'; expected netN.0.");
        return [.. frameworks.Order(StringComparer.Ordinal)];
    }

    private static async Task<BuiltTarget> BuildFrameworkAsync(BuildContext context, string framework)
    {
        var committed = context.Committed;
        var publishDir = Path.Combine(context.Staging, framework);
        await PublishAsync(context, framework, publishDir);
        var frameworkEvaluation = await EvaluateAsync(context.Project, framework, context.ProcessRunner, includeFrameworkAssemblies: true);
        var sharedNames = await ReadHostSharedNamesAsync(frameworkEvaluation, framework);

        var depsPath = Path.Combine(publishDir, context.Plugin + ".deps.json");
        if (!File.Exists(depsPath)) throw new PackException($"Publish for {framework} did not produce its deps.json.");
        using var deps = JsonDocument.Parse(await File.ReadAllTextAsync(depsPath));
        CheckFrameworkProvidedAssemblies(deps.RootElement, sharedNames, frameworkEvaluation.FrameworkAssemblies, framework, context.Plugin);
        StripPublishDirectory(context, framework, publishDir, sharedNames, deps.RootElement);

        if (NativePluginFile.IsIn(publishDir))
            throw new PackException($"Publish for {framework} produced '{NativePluginFile.FileName}', the file that marks a native plugin. Remove it from the project.");
        var dllPath = Path.Combine(publishDir, committed.EntryName);
        if (!File.Exists(dllPath)) throw new PackException($"Publish for {framework} did not produce {committed.EntryName}.");
        var sdkVersion = FindSdkVersion(deps.RootElement);
        if (committed.Floor.Major != sdkVersion.Major)
            throw new PackException($"The {framework} build references Reeve.PluginAbstractions {sdkVersion}, but the manifest's minSdkVersion is {committed.Floor}. "
                + "The floor must be in the same major version as the SDK the plugin is built against.");
        var declaration = DescribeBuild(context, framework, dllPath);
        var hash = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(dllPath))).ToLowerInvariant();
        var build = new JsonObject
        {
            ["targetFramework"] = framework,
            ["sha256"] = hash,
            ["minSdkVersion"] = (committed.Floor >= sdkVersion ? committed.Floor : sdkVersion).ToString()
        };
        var digest = context.Signed ? Reeve.PluginPackaging.PluginBuildDigest.Compute(publishDir, committed.EntryName).Digest : null;
        return new BuiltTarget(framework, build, digest, declaration);
    }

    private static async Task PublishAsync(BuildContext context, string framework, string publishDir)
    {
        var version = context.Committed.Version;
        await RunProcessAsync("dotnet", ["publish", context.Project, "--configuration", "Release", "--framework", framework,
            "--output", publishDir, "-p:EnableDynamicLoading=true", "-p:ReeveStripHostSharedOnPublish=true", "-p:ReeveDeclareOnBuild=false",
            "-p:Version=" + version, "-p:InformationalVersion=" + version], Path.GetDirectoryName(context.Project)!, context.ProcessRunner);
    }

    private static async Task<HashSet<string>> ReadHostSharedNamesAsync(Evaluation frameworkEvaluation, string framework)
    {
        var sharedPath = frameworkEvaluation.Properties.GetValueOrDefault("ReeveHostSharedAssembliesFile");
        if (string.IsNullOrWhiteSpace(sharedPath))
            throw new PackException($"The project for {framework} has no Reeve.PluginAbstractions reference. "
                + "pack takes that list and the SDK version behind minSdkVersion from the package, so a native plugin build references it, a workflow-block-only plugin included.");
        if (!File.Exists(sharedPath))
            throw new PackException($"Reeve.PluginAbstractions did not resolve its host-shared assembly list for {framework}.");
        var sharedNames = (await File.ReadAllLinesAsync(sharedPath))
            .Select(line => line.Trim())
            .Where(line => line.Length > 0 && !line.StartsWith('#'))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (sharedNames.Count == 0) throw new PackException($"The resolved host-shared assembly list for {framework} is empty.");
        return sharedNames;
    }

    private static void StripPublishDirectory(BuildContext context, string framework, string publishDir, HashSet<string> sharedNames, JsonElement deps)
    {
        var plugin = context.Plugin;
        var removed = PackLayerStrip.Strip(publishDir, plugin, sharedNames, deps);
        context.Log.LogInformation("Stripped {Count} file(s) reachable only through host-shared packages from {Framework}: {Files}",
            removed.Count, framework, string.Join(", ", removed));
        foreach (var path in Directory.EnumerateFiles(publishDir, "*", SearchOption.AllDirectories))
            if (sharedNames.Contains(Path.GetFileNameWithoutExtension(path)) || PluginReleaseFiles.IsDebugSymbols(path)) File.Delete(path);
        foreach (var path in Directory.EnumerateFiles(publishDir, ManifestFileName, SearchOption.AllDirectories)) File.Delete(path);
        PackLayerStrip.VerifyClosure(publishDir, plugin, sharedNames, deps);
    }

    private static PluginDeclaration DescribeBuild(BuildContext context, string framework, string dllPath)
    {
        try { return BuildDeclaration.Describe(dllPath, context.Committed.PluginTypeId, context.Host); }
        catch (DeclareException ex) { throw new PackException($"The {framework} build: {ex.Message}"); }
    }

    private static string AssembleManifest(
        CommittedManifest committed, string? signedBy, List<BuiltTarget> built, PluginDeclaration declaration, MLDsa? signingKey)
    {
        var manifest = committed.Manifest;
        var builds = new JsonArray();
        foreach (var target in built) builds.Add(target.Build);
        foreach (var key in new[] { "sha256", "signature", "minSdkVersion", "minBackendVersion", "compatibility" }) manifest.Remove(key);
        manifest["version"] = committed.Version;
        if (signedBy is not null) manifest["signedBy"] = signedBy;
        manifest["builds"] = builds;
        manifest[PluginDeclarationSchema.Member] = PluginDeclarations.ToNode(declaration);
        if (signingKey is not null) SignBuilds(manifest, built, signingKey);
        return manifest.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    private static void SignBuilds(JsonObject manifest, List<BuiltTarget> built, MLDsa signingKey)
    {
        var coveredText = manifest.ToJsonString();
        foreach (var target in built)
        {
            var build = target.Build;
            var manifestDigest = PluginManifestDigest.Compute(coveredText, target.Target);
            build[PluginManifestDigest.DeclaredDigestMember] = manifestDigest;
            build["signature"] = Convert.ToBase64String(
                signingKey.SignData(Reeve.PluginPackaging.PluginBuildDigest.Payload(target.Digest!, manifestDigest)));
        }
    }

    private static void RefuseManifestTheBackendWouldRefuse(string manifestJson, string manifestText, PluginDeclaration declaration)
    {
        if (Encoding.UTF8.GetByteCount(manifestText) > PluginManifestLimits.MaxManifestBytes)
            throw new PackException($"manifest_too_large: the manifest pack writes exceeds the {PluginManifestLimits.MaxManifestBytes} byte limit of the backend.");
        PluginManifestDocument written;
        try { written = PluginManifestReader.Read(manifestJson, section => Reeve.PluginDeployment.PluginDeploymentRule.Refuse(section, out _)); }
        catch (PluginManifestException ex)
        {
            throw new PackException($"The backend would refuse the written manifest ({ex.Reason}): {ex.Message}");
        }
        if (written.DeclaredProblem is { } declaredProblem)
            throw new PackException($"{PluginManifestReasons.InvalidDeclaration}: {declaredProblem}");
        if (!PluginConfigHostToken.AnyIn(written.Permissions.Hosts)) return;
        var faults = PluginConfigHostToken.DeclaredFaults(declaration.Factory, written.PluginTypeId, written.Permissions.Hosts);
        if (faults.Count > 0)
            throw new PackException("The backend would refuse the build (invalid_manifest): Manifest 'hosts': "
                + string.Join("; ", faults.Select(f => $"{f.Code}: {f.Message}")));
    }

    private static void ReplaceOutput(
        string output, string staging, List<string> previousOutput, string[] targets, string stagedManifest, string stagedTar)
    {
        foreach (var old in previousOutput)
            if (Directory.Exists(old)) Directory.Delete(old, recursive: true); else File.Delete(old);
        foreach (var target in targets) Directory.Move(Path.Combine(staging, target), Path.Combine(output, target));
        File.Move(stagedManifest, Path.Combine(output, ManifestFileName));
        File.Move(stagedTar, Path.Combine(output, "layer.tar"));
    }

    private static void TryDelete(string directory)
    {
        try { Directory.Delete(directory, recursive: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private static List<string> ClassifyOutput(string output, string manifestPath)
    {
        if (File.Exists(output)) throw new PackException($"The output path is a file: {output}");
        if (!Directory.Exists(output)) return [];
        if (string.Equals(Path.Combine(output, ManifestFileName), manifestPath, StringComparison.Ordinal))
            throw new PackException($"The output directory {output} holds the committed manifest; refusing to replace it.");
        var entries = Directory.GetFileSystemEntries(output);
        static bool Owned(string path)
        {
            var name = Path.GetFileName(path);
            return Directory.Exists(path)
                ? FrameworkName().IsMatch(name) || PluginRuntimeIdentifiers.All.Contains(name) || name.StartsWith(StagingPrefix, StringComparison.Ordinal)
                : name is ManifestFileName or "layer.tar";
        }
        var onlyStaging = entries.All(path => Directory.Exists(path) && Path.GetFileName(path).StartsWith(StagingPrefix, StringComparison.Ordinal));
        if (entries.Length > 0 && (!entries.All(Owned) || !(onlyStaging || File.Exists(Path.Combine(output, ManifestFileName)))))
            throw new PackException($"The output directory {output} is not empty and does not hold a previous pack output; refusing to delete its content.");
        return [.. entries];
    }

    internal const string Usage = """
        reeve-plugindev pack --project <plugin.csproj> [--manifest <path>] [--out <dir>] (--key <ml-dsa-65-pem> [--signed-by <label>] | --unsigned) [--version <semver>]
        reeve-plugindev pack --build <linux-x64|linux-arm64>=<dir> [--build ...] [--manifest <path>] ... (a native plugin)
          Publishes every evaluated target framework, strips what the host provides and the debug symbols (.pdb), signs
          each build with --key (ML-DSA-65) and writes <out>/<tfm>/..., <out>/reeve-plugin.json and <out>/layer.tar. With --build it packs a native plugin, whose manifest names an
          'executable' and has a 'declared' section: it takes the files of each directory as they are, checks that the
          executable is a glibc program for that platform that needs libreeve.so.1 and adds reeve-native.json. --signed-by sets
          the manifest's signedBy label (a signedBy already in the committed manifest is kept); the host compares it with
          the label of the trusted key. Without --key, pack refuses unless --unsigned says the release is meant to carry
          no signature. A signature covers the build's files and the manifest: the payload is
          reeve-build-v2:<build digest>:<manifest digest>, and the manifest digest is the SHA-256 of the RFC 8785 canonical
          form of reeve-plugin.json without its signature, with builds reduced to the signed build's own entry. A signed
          pack refuses a number that is not an integer within +-2^53 and a repeated member name.
          Make the key with: openssl genpkey -algorithm ML-DSA-65 -out key.pem (OpenSSL 3.5 or newer). The base64
          public key a host trusts is: openssl pkey -in key.pem -pubout -outform DER | tail -c 1952 | openssl base64 -A
        """;

    private static string? ResolveSignedBy(string? raw)
    {
        if (raw is null) return null;
        var label = raw.Trim();
        if (label.Length == 0 || label == "true") throw new PackException("--signed-by requires a label.");
        if (label.Length > 200 || label.Any(char.IsControl)) throw new PackException("--signed-by must be at most 200 characters without control characters.");
        return label;
    }

    private static string? ReleaseTagFromEnvironment() =>
        string.Equals(Environment.GetEnvironmentVariable("GITHUB_REF_TYPE"), "tag", StringComparison.Ordinal)
            ? Environment.GetEnvironmentVariable("GITHUB_REF_NAME")
            : null;

    internal static string ResolveVersion(string? raw)
    {
        var candidate = raw?.Trim() ?? "";
        var slash = candidate.LastIndexOf('/');
        if (slash >= 0) candidate = candidate[(slash + 1)..];
        if (candidate.StartsWith('v')) candidate = candidate[1..];
        if (!StrictSemVer().IsMatch(candidate) || !SemVer.TryParse(candidate, out _))
            throw new PackException($"Could not resolve a SemVer release version (got '{raw}'). Tag the release as vX.Y.Z or pass --version.");
        return candidate;
    }

    private static async Task<Evaluation> EvaluateAsync(string project, string? framework, ProcessRunner? processRunner, bool includeFrameworkAssemblies = false)
    {
        var args = new List<string> { "msbuild", project, "-nologo", "-getProperty:TargetFrameworks,TargetFramework,ReeveHostSharedAssembliesFile" };
        if (includeFrameworkAssemblies) args.AddRange(["-target:ResolveTargetingPackAssets", "-getItem:Reference"]);
        if (framework is not null) args.Add("-property:TargetFramework=" + framework);
        var result = await RunProcessAsync("dotnet", args, Path.GetDirectoryName(project)!, processRunner);
        using var json = JsonDocument.Parse(result);
        var properties = json.RootElement.GetProperty("Properties").EnumerateObject()
            .Where(p => p.Value.ValueKind == JsonValueKind.String)
            .ToDictionary(p => p.Name, p => p.Value.GetString() ?? "", StringComparer.Ordinal);
        var provided = new Dictionary<string, Version>(StringComparer.OrdinalIgnoreCase);
        if (json.RootElement.TryGetProperty("Items", out var items) && items.TryGetProperty("Reference", out var references))
            foreach (var reference in references.EnumerateArray())
                if (reference.TryGetProperty("FrameworkReferenceName", out _)
                    && reference.TryGetProperty("AssemblyName", out var name) && reference.TryGetProperty("AssemblyVersion", out var assemblyVersion)
                    && Version.TryParse(assemblyVersion.GetString(), out var parsedVersion))
                    provided[name.GetString()!] = parsedVersion;
        return new Evaluation(properties, provided);
    }

    private static async Task<string> RunProcessAsync(string file, IEnumerable<string> arguments, string workingDirectory, ProcessRunner? processRunner)
    {
        if (processRunner is not null) return await processRunner(file, arguments, workingDirectory);
        var start = new ProcessStartInfo(file) { WorkingDirectory = workingDirectory, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new PackException($"Could not start {file}.");
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        var output = await stdout;
        var error = await stderr;
        if (process.ExitCode != 0) throw new PackException($"{file} failed ({process.ExitCode}): {error.Trim()}\n{output.Trim()}");
        return output;
    }

    private static SemVer FindSdkVersion(JsonElement deps) =>
        SdkCompatibility.BuiltAgainst(deps)
            ?? throw new PackException("The build deps.json does not name a version of Reeve.PluginAbstractions.");

    private static SemVer CommittedFloor(JsonObject manifest)
    {
        if (manifest.ContainsKey("minBackendVersion"))
            throw new PackException(
                "The plugin manifest declares 'minBackendVersion'. It was renamed 'minSdkVersion' and names the Reeve SDK version the plugin needs, "
                + "not an application version. Rename 'minBackendVersion' to 'minSdkVersion' and set it to an SDK version such as 1.4.0.");
        var text = manifest["minSdkVersion"] is JsonValue value && value.TryGetValue<string>(out var declared) ? declared : null;
        if (text is null)
            throw new PackException("The plugin manifest requires a committed 'minSdkVersion', the lowest Reeve SDK version the plugin runs on.");
        return SemVer.TryParse(text, out var floor)
            ? floor
            : throw new PackException($"The plugin manifest's 'minSdkVersion' ('{text}') is not a version.");
    }

    private static void CheckFrameworkProvidedAssemblies(JsonElement deps, HashSet<string> sharedNames,
        Dictionary<string, Version> frameworkAssemblies, string framework, string plugin)
    {
        var libraries = deps.GetProperty("libraries");
        foreach (var target in deps.GetProperty("targets").EnumerateObject())
        {
            foreach (var library in target.Value.EnumerateObject().Where(library => IsPackage(libraries, library.Name)))
            {
                foreach (var asset in RuntimeAssets(library))
                {
                    if (ReferencedAboveFramework(asset, sharedNames, frameworkAssemblies) is not var (assemblyName, referenced, provided)) continue;
                    throw new PackException($"{framework} references host-shared assembly {assemblyName} {referenced}, above the {provided} its framework provides: "
                        + DescribePuller(target.Value, library.Name, plugin));
                }
            }
        }
    }

    private static IEnumerable<JsonProperty> RuntimeAssets(JsonProperty library) =>
        new[] { "runtime", "runtimeTargets" }
            .Where(assetKind => library.Value.TryGetProperty(assetKind, out _))
            .SelectMany(assetKind => library.Value.GetProperty(assetKind).EnumerateObject());

    private static bool IsPackage(JsonElement libraries, string name) =>
        libraries.TryGetProperty(name, out var metadata)
        && string.Equals(metadata.TryGetProperty("type", out var type) ? type.GetString() : null, "package", StringComparison.OrdinalIgnoreCase);

    private static (string AssemblyName, Version Referenced, Version Provided)? ReferencedAboveFramework(
        JsonProperty asset, HashSet<string> sharedNames, Dictionary<string, Version> frameworkAssemblies)
    {
        var assemblyName = Path.GetFileNameWithoutExtension(asset.Name);
        if (!sharedNames.Contains(assemblyName) || !frameworkAssemblies.TryGetValue(assemblyName, out var provided)) return null;
        if (!asset.Value.TryGetProperty("assemblyVersion", out var versionText) || !Version.TryParse(versionText.GetString(), out var referenced)) return null;
        return referenced > provided ? (assemblyName, referenced, provided) : null;
    }

    private static string DescribePuller(JsonElement target, string offending, string plugin)
    {
        var rootKey = target.EnumerateObject().Select(p => p.Name).FirstOrDefault(key => key.StartsWith(plugin + "/", StringComparison.OrdinalIgnoreCase));
        if (rootKey is null) return $"package {offending}.";
        var parents = new Dictionary<string, string> { [rootKey] = "" };
        var queue = new Queue<string>([rootKey]);
        while (queue.Count > 0 && !parents.ContainsKey(offending))
        {
            var key = queue.Dequeue();
            if (!target.TryGetProperty(key, out var node) || !node.TryGetProperty("dependencies", out var dependencies)) continue;
            foreach (var dependency in dependencies.EnumerateObject())
            {
                var next = dependency.Name + "/" + dependency.Value.GetString();
                if (!parents.TryAdd(next, key)) continue;
                queue.Enqueue(next);
            }
        }
        if (!parents.ContainsKey(offending)) return $"package {offending}.";
        var chain = new List<string>();
        for (var key = offending; key != rootKey; key = parents[key]) chain.Insert(0, key.Replace('/', ' '));
        return chain.Count == 1
            ? $"referenced directly as package {chain[0]}."
            : $"pulled in by package {chain[0]} ({string.Join(" -> ", chain)}).";
    }

    private static string RequiredString(JsonObject obj, string key) => obj[key]?.GetValue<string>() is { Length: > 0 } value
        ? value : throw new PackException($"The plugin manifest requires a non-empty '{key}'.");

    private const string KeyAdvice = "Generate a signing key with: openssl genpkey -algorithm ML-DSA-65 -out key.pem (OpenSSL 3.5 or newer).";

    private static MLDsa ImportPrivateKey(string pem)
    {
        if (!MLDsa.IsSupported)
            throw new PackException("This platform's crypto provider has no ML-DSA-65, so pack cannot sign. Sign in CI on Linux with OpenSSL 3.5 or newer, for example on ubuntu-26.04, as the plugin template's release workflow does.");
        if (PemEncoding.TryFind(pem, out var encrypted) && pem.AsSpan(encrypted.Label).SequenceEqual("ENCRYPTED PRIVATE KEY"))
            throw new PackException("The --key file is an encrypted private key, and pack does not accept encrypted keys. Write an unencrypted copy with: openssl pkey -in encrypted.pem -out key.pem");
        if (!PemEncoding.TryFind(pem, out var fields) || !pem.AsSpan(fields.Label).SequenceEqual("PRIVATE KEY"))
            throw new PackException($"The --key file is not a PKCS#8 PEM private key. {KeyAdvice}");
        MLDsa key;
        try { key = MLDsa.ImportFromPem(pem); }
        catch (Exception ex) when (ex is CryptographicException or ArgumentException)
        {
            throw new PackException($"The --key file is not an ML-DSA-65 private key in PKCS#8 PEM. {KeyAdvice}");
        }
        if (key.Algorithm != MLDsaAlgorithm.MLDsa65)
        {
            key.Dispose();
            throw new PackException($"The --key file is an ML-DSA key of another parameter set; releases are signed with ML-DSA-65. {KeyAdvice}");
        }
        return key;
    }

    private static async Task WriteLayerTarAsync(string root, IReadOnlyList<string> targets, string? executable, string manifestPath, string tarPath)
    {
        const UnixFileMode Data = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead;
        const UnixFileMode Program = Data | UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;
        var programs = executable is null ? [] : targets.Select(target => $"{target}/{executable}").ToHashSet(StringComparer.Ordinal);
        var files = targets
            .SelectMany(target => Directory.EnumerateFiles(Path.Combine(root, target), "*", SearchOption.AllDirectories))
            .Append(manifestPath)
            .Select(file => (Name: Path.GetRelativePath(root, file).Replace(Path.DirectorySeparatorChar, '/'), Path: file))
            .OrderBy(file => file.Name, StringComparer.Ordinal);
        await using var stream = File.Create(tarPath);
        using var writer = new TarWriter(stream, TarEntryFormat.Ustar, leaveOpen: true);
        foreach (var (name, path) in files)
        {
            await using var input = File.OpenRead(path);
            var entry = new UstarTarEntry(TarEntryType.RegularFile, name)
            {
                DataStream = input,
                ModificationTime = DateTimeOffset.UnixEpoch,
                Mode = programs.Contains(name) ? Program : Data,
                Uid = 0,
                Gid = 0,
                UserName = "",
                GroupName = ""
            };
            await writer.WriteEntryAsync(entry);
        }
    }
}
