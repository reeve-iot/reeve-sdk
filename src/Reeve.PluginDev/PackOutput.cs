using System.Formats.Tar;
using System.Text;
using Reeve.PluginPackaging;
using Reeve.PluginPackaging.Declarations;
using Reeve.PluginPackaging.Hosts;

namespace Reeve.PluginDev;

internal sealed record PackedFile(string Name, string Path);

internal static class PackOutput
{
    public const string ManifestFileName = "reeve-plugin.json";
    public const string LayerFileName = "layer.tar";
    public const string StagingPrefix = ".pack-staging-";

    public static void RefuseManifestTheBackendWouldRefuse(string manifestJson, string manifestText, PluginDeclaration declaration)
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

    public static HashSet<string> ProgramsOf(IEnumerable<string> targets, string? executable) =>
        executable is null ? [] : targets.Select(target => $"{target}/{executable}").ToHashSet(StringComparer.Ordinal);

    public static async Task WriteLayerAsync(IEnumerable<PackedFile> files, IReadOnlySet<string> programs, string layerPath)
    {
        const UnixFileMode Data = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead;
        const UnixFileMode Program = Data | UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;
        await using (var stream = File.Create(layerPath))
        await using (var writer = new TarWriter(stream, TarEntryFormat.Ustar, leaveOpen: true))
        {
            foreach (var (name, path) in files.OrderBy(file => file.Name, StringComparer.Ordinal))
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

        var size = new FileInfo(layerPath).Length;
        if (size >= PackCommand.DefaultLayerCapBytes)
            throw new PackException($"The plugin layer is {size} bytes and exceeds the {PackCommand.DefaultLayerCapBytes} byte extraction cap of the backend.");
    }
}
