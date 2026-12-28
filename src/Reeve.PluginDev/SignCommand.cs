using System.Formats.Tar;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Reeve.PluginPackaging;

namespace Reeve.PluginDev;

public static class SignCommand
{
    public delegate Task<string> KeyReader(string path);
    public delegate void FileMover(string source, string destination);

    private const string PackAgain = "Pack the plugin again with --unsigned and sign that output.";

    internal const string Usage = """
        reeve-plugindev sign [--pack <dir>] --key <ml-dsa-65-pem> [--signed-by <label>]
          Signs the output of `reeve-plugindev pack --unsigned` in place: it writes manifestSha256, signature and signedBy
          into <dir>/reeve-plugin.json and a new <dir>/layer.tar (<dir> is reeve-plugin-pack by default). It builds, restores
          and loads nothing of the plugin, so the key can stay in a job that runs none of the plugin's code. It refuses an
          output that is signed already, whose files are not the ones in its layer.tar, or whose entry file is not the one
          the manifest names. --key and --signed-by are those of pack.
        """;

    private sealed record PackedBuild(string Target, IReadOnlyList<(PackedFile File, string Sha256)> Files, string Digest);

    public static async Task<int> RunAsync(string[] args, ILogger log, KeyReader? readKey = null, FileMover? move = null)
    {
        try
        {
            await SignAsync(CommandLineArgs.Parse(args), log, readKey ?? (path => File.ReadAllTextAsync(path)), move ?? ((source, destination) => File.Move(source, destination, overwrite: true)));
            return 0;
        }
        catch (Exception ex) when (ex is PackException or ArgumentException or FormatException or JsonException or IOException or InvalidDataException
            or InvalidOperationException or CryptographicException or UnauthorizedAccessException or PluginBuildDigestException or PluginManifestDigestException)
        {
            await Console.Error.WriteLineAsync($"sign: {ex.Message}");
            return 1;
        }
    }

    private static async Task SignAsync(IReadOnlyDictionary<string, string> parsed, ILogger log, KeyReader readKey, FileMover move)
    {
        var directory = Path.GetFullPath(parsed.GetValueOrDefault("pack") ?? "reeve-plugin-pack");
        var keyPath = parsed.Require("key");
        var signedBy = ReleaseSigning.ResolveSignedBy(parsed.GetValueOrDefault("signed-by"));
        var manifestPath = Path.Combine(directory, PackOutput.ManifestFileName);
        var layerPath = Path.Combine(directory, PackOutput.LayerFileName);
        if (!File.Exists(manifestPath) || !File.Exists(layerPath))
            throw new PackException($"{directory} does not hold {PackOutput.ManifestFileName} and {PackOutput.LayerFileName}, the output of pack.");
        if (!File.Exists(keyPath)) throw new PackException($"Signing key file not found: {keyPath}");

        foreach (var path in new[] { manifestPath, layerPath })
            if (new FileInfo(path).LinkTarget is not null || !IsRegularFile(path)) throw new PackException($"{path} is not a regular file. {PackAgain}");

        var manifestBytes = await File.ReadAllBytesAsync(manifestPath);
        var text = Encoding.UTF8.GetString(manifestBytes);
        var document = ReadUnsigned(text);
        var targets = document.Builds!.Select(build => build.Target!).ToArray();
        foreach (var target in targets) PluginManifestDigest.Compute(text, target);
        var manifest = JsonNode.Parse(text)!.AsObject();
        if (signedBy is not null) manifest["signedBy"] = signedBy;
        else if (!ReleaseSigning.HasSignerLabel(manifest))
            throw new PackException("--key needs --signed-by <label> (or a signedBy in the manifest): hosts flag a release whose signer label changed.");

        RefuseUnexpectedEntries(directory, targets);
        var builds = document.Builds!.Select(build => ReadBuild(directory, build, document.EntryFileName!)).ToArray();
        var files = builds.SelectMany(build => build.Files).ToArray();
        var hashes = files.ToDictionary(file => file.File.Name, file => file.Sha256, StringComparer.Ordinal);
        hashes[PackOutput.ManifestFileName] = HashOf(manifestBytes);
        RefuseOtherFilesThanTheLayer(layerPath, hashes);

        using var signingKey = ReleaseSigning.ImportPrivateKey(await readKey(keyPath));
        ReleaseSigning.SignBuilds(manifest, builds.ToDictionary(build => build.Target, build => build.Digest), signingKey);
        var manifestJson = manifest.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
        var manifestText = manifestJson + Environment.NewLine;
        PackOutput.RefuseManifestTheBackendWouldRefuse(manifestJson, manifestText, document.Declared!);

        var staging = Path.Combine(directory, PackOutput.StagingPrefix + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        try
        {
            var stagedManifest = Path.Combine(staging, PackOutput.ManifestFileName);
            var stagedLayer = Path.Combine(staging, PackOutput.LayerFileName);
            var signedBytes = Encoding.UTF8.GetBytes(manifestText);
            await File.WriteAllBytesAsync(stagedManifest, signedBytes);
            await PackOutput.WriteLayerAsync(
                [.. files.Select(file => file.File), new PackedFile(PackOutput.ManifestFileName, stagedManifest)], PackOutput.ProgramsOf(targets, document.Executable), stagedLayer);
            hashes[PackOutput.ManifestFileName] = HashOf(signedBytes);
            RefuseOtherFilesThanTheLayer(stagedLayer, hashes);
            move(stagedManifest, manifestPath);
            try { move(stagedLayer, layerPath); }
            catch
            {
                await File.WriteAllBytesAsync(manifestPath, manifestBytes);
                throw;
            }
        }
        finally
        {
            Directory.Delete(staging, recursive: true);
        }

        log.LogInformation("Signed {BuildCount} build(s) in {Output}", builds.Length, directory);
    }

    private static PluginManifestDocument ReadUnsigned(string text)
    {
        PluginManifestDocument document;
        try { document = PluginManifestReader.Read(text, section => Reeve.PluginDeployment.PluginDeploymentRule.Refuse(section, out _)); }
        catch (PluginManifestException ex)
        {
            throw new PackException($"The backend would refuse the packed manifest ({ex.Reason}): {ex.Message}");
        }

        if (document.Builds is not { Count: > 0 } builds || document.Declared is null)
            throw new PackException($"{PackOutput.ManifestFileName} is not a manifest pack wrote: it needs 'builds' and a valid 'declared' section. {PackAgain}");
        if (builds.Any(build => build.Signature is not null))
            throw new PackException($"The release is signed already. {PackAgain}");
        return document;
    }

    private static void RefuseUnexpectedEntries(string directory, string[] targets)
    {
        var expected = targets.Append(PackOutput.ManifestFileName).Append(PackOutput.LayerFileName).ToHashSet(StringComparer.Ordinal);
        foreach (var entry in Directory.EnumerateFileSystemEntries(directory).Select(entry => Path.GetFileName(entry)))
            if (!expected.Contains(entry)) throw new PackException($"'{entry}' in {directory} does not belong to the output of pack. {PackAgain}");
        foreach (var target in targets)
        {
            var build = new DirectoryInfo(Path.Combine(directory, target));
            if (!build.Exists || build.LinkTarget is not null) throw new PackException($"The manifest names the build '{target}', and {directory} has no directory of that name. {PackAgain}");
        }
    }

    private static PackedBuild ReadBuild(string directory, PluginBuildDeclaration build, string entryFileName)
    {
        var target = build.Target!;
        var root = Path.Combine(directory, target);
        var listed = PluginBuildDigest.Files(root);
        var paths = listed.Select(file => file.FullPath).ToHashSet(StringComparer.Ordinal);
        foreach (var path in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
            if (!paths.Contains(path)) throw new PackException($"The build '{target}' holds '{Path.GetFileName(path)}', a file the host writes itself and no signature covers. {PackAgain}");
        if (listed.FirstOrDefault(file => !IsRegularFile(file.FullPath)) is { } special)
            throw new PackException($"'{special.RelativePath}' of the build '{target}' is not a regular file. {PackAgain}");
        var hashed = listed.Select(file => (Sha256: HashOf(file.FullPath), file.RelativePath)).ToArray();
        if (hashed.FirstOrDefault(file => file.RelativePath == entryFileName).Sha256 != build.Sha256)
            throw new PackException($"'{entryFileName}' of the build '{target}' is not the file whose sha256 the manifest names. {PackAgain}");
        return new PackedBuild(target, [.. listed.Zip(hashed, (file, hash) => (new PackedFile($"{target}/{file.RelativePath}", file.FullPath), hash.Sha256))], PluginBuildDigest.DigestOf(hashed));
    }

    private static void RefuseOtherFilesThanTheLayer(string layerPath, Dictionary<string, string> hashes)
    {
        var missing = new Dictionary<string, string>(hashes, StringComparer.Ordinal);
        foreach (var (name, sha256) in EntriesOf(layerPath))
        {
            if (sha256 is null || !missing.Remove(name, out var expected))
                throw new PackException($"{PackOutput.LayerFileName} holds '{name}', which is not a file of the output. {PackAgain}");
            if (sha256 != expected)
                throw new PackException($"'{name}' is not the file that was packed into {PackOutput.LayerFileName}. {PackAgain}");
        }

        if (missing.Count > 0)
            throw new PackException($"'{missing.Keys.Order(StringComparer.Ordinal).First()}' is not in {PackOutput.LayerFileName}. {PackAgain}");
    }

    private static List<(string Name, string? Sha256)> EntriesOf(string layerPath)
    {
        var entries = new List<(string, string?)>();
        try
        {
            using var stream = File.OpenRead(layerPath);
            using var reader = new TarReader(stream);
            while (reader.GetNextEntry() is { } entry)
                entries.Add((entry.Name, entry.EntryType == TarEntryType.RegularFile ? HashOf(entry.DataStream ?? Stream.Null) : null));
        }
        catch (Exception ex) when (ex is not (IOException or UnauthorizedAccessException or OutOfMemoryException))
        {
            throw new PackException($"{PackOutput.LayerFileName} is not a layer pack wrote: {ex.Message} {PackAgain}");
        }

        return entries;
    }

    private static bool IsRegularFile(string path)
    {
        if (new FileInfo(path).Length > 0) return true;
        using var described = new MemoryStream();
        try
        {
            using (var writer = new TarWriter(described, TarEntryFormat.Ustar, leaveOpen: true)) writer.WriteEntry(path, "file");
        }
        catch (IOException) { return false; }

        described.Position = 0;
        using var reader = new TarReader(described);
        return reader.GetNextEntry()?.EntryType == TarEntryType.RegularFile;
    }

    private static string HashOf(string path)
    {
        using var stream = File.OpenRead(path);
        return HashOf(stream);
    }

    private static string HashOf(Stream stream) => Convert.ToHexStringLower(SHA256.HashData(stream));

    private static string HashOf(byte[] content) => Convert.ToHexStringLower(SHA256.HashData(content));
}
