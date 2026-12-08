using System.Text.Json;
using Reeve.PluginPackaging;

namespace Reeve.PluginDev;

internal static class DepsSdkVersion
{
    public static SemVer? NextTo(string dllPath)
    {
        var depsPath = Path.ChangeExtension(dllPath, ".deps.json");
        if (!File.Exists(depsPath))
            return null;
        using var deps = JsonDocument.Parse(File.ReadAllText(depsPath));
        return Find(deps.RootElement);
    }

    public static SemVer? Find(JsonElement deps)
    {
        if (!deps.TryGetProperty("libraries", out var libraries))
            return null;
        foreach (var library in libraries.EnumerateObject())
            if (library.Name.StartsWith("Reeve.PluginAbstractions/", StringComparison.OrdinalIgnoreCase))
                return SemVer.TryParse(library.Name[(library.Name.IndexOf('/') + 1)..], out var version) ? version : null;
        return null;
    }
}
