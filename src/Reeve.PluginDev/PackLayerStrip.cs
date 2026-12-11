using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.Json;

namespace Reeve.PluginDev;

internal static class PackLayerStrip
{
    public static IReadOnlyList<string> Strip(string dir, string plugin, HashSet<string> shared, JsonElement deps)
    {
        var target = SelectTarget(deps);
        var owns = OwnedPaths(target);
        var graph = new LibraryGraph(target, owns, shared);

        var root = graph.KeyFor(plugin) ?? throw new PackException($"{plugin} does not appear in its own deps.json targets.");
        if (!graph.HasBarrier())
            throw new PackException("No host-shared package is visible in the deps.json, so the strip would be a silent no-op.");

        var doomed = Unclaimed(dir, owns, graph.LiveFrom(root));
        foreach (var rel in doomed) File.Delete(Path.Combine(dir, rel));
        DeleteEmptyDirectories(dir);
        return doomed;
    }

    public static void VerifyClosure(string dir, string plugin, HashSet<string> shared, JsonElement deps)
    {
        var provided = ProvidedAssemblyNames(deps);

        if (!File.Exists(Path.Combine(dir, plugin + ".dll")))
            throw new PackException($"{plugin}.dll is not in the layer, so nothing can vouch for what the strip left behind.");
        var (walked, missing) = WalkReferences(dir, plugin, shared, provided);

        if (walked == 1) throw new PackException($"{plugin}.dll declares no assembly references, so the layer cannot be verified.");
        if (missing.Count > 0)
            throw new PackException("The strip removed assemblies the plugin's IL references: " + string.Join(", ", missing.Distinct()));
    }

    private static Dictionary<string, HashSet<string>> OwnedPaths(JsonElement target)
    {
        var owns = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var lib in target.EnumerateObject())
            owns[lib.Name] = PathsOf(lib.Value);
        return owns;
    }

    private static HashSet<string> PathsOf(JsonElement lib)
    {
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var section in new[] { "runtime", "native" })
            if (lib.TryGetProperty(section, out var files))
                foreach (var file in files.EnumerateObject()) paths.Add(Path.GetFileName(file.Name));
        if (lib.TryGetProperty("runtimeTargets", out var runtimeTargets))
            foreach (var file in runtimeTargets.EnumerateObject()) paths.Add(file.Name.Replace('/', Path.DirectorySeparatorChar));
        return paths;
    }

    private sealed class LibraryGraph(JsonElement target, Dictionary<string, HashSet<string>> owns, HashSet<string> shared)
    {
        public string? KeyFor(string name) => target.EnumerateObject()
            .Select(p => p.Name).FirstOrDefault(key => NameOf(key).Equals(name, StringComparison.OrdinalIgnoreCase));

        public bool HasBarrier() => target.EnumerateObject().Any(p => IsBarrier(p.Name));

        public HashSet<string> LiveFrom(string root)
        {
            var live = new HashSet<string>(StringComparer.Ordinal) { root };
            var queue = new Queue<string>([root]);
            while (queue.Count > 0)
            {
                if (!target.TryGetProperty(queue.Dequeue(), out var lib) || !lib.TryGetProperty("dependencies", out var dependencies)) continue;
                foreach (var dependency in dependencies.EnumerateObject())
                {
                    var key = KeyFor(dependency.Name);
                    if (key is null || IsBarrier(key) || !live.Add(key)) continue;
                    queue.Enqueue(key);
                }
            }

            return live;
        }

        private static string NameOf(string key) => key.Split('/')[0];

        private bool IsBarrier(string key) => owns[key].Any(p => !p.Contains(Path.DirectorySeparatorChar)
            && p.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)
            && shared.Contains(Path.GetFileNameWithoutExtension(p)));
    }

    private static string[] Unclaimed(string dir, Dictionary<string, HashSet<string>> owns, HashSet<string> live)
    {
        var claims = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, paths) in owns)
        {
            foreach (var path in paths)
            {
                if (!claims.TryGetValue(path, out var list))
                {
                    list = [];
                    claims[path] = list;
                }

                list.Add(key);
            }
        }

        return Directory.GetFiles(dir, "*", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(dir, file))
            .Where(rel => claims.TryGetValue(rel, out var keys) && !keys.Any(live.Contains))
            .Order(StringComparer.Ordinal).ToArray();
    }

    private static void DeleteEmptyDirectories(string dir)
    {
        foreach (var directory in Directory.GetDirectories(dir, "*", SearchOption.AllDirectories).OrderByDescending(p => p.Length))
            if (!Directory.EnumerateFileSystemEntries(directory).Any()) Directory.Delete(directory);
    }

    private static HashSet<string> ProvidedAssemblyNames(JsonElement deps)
    {
        var provided = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var lib in SelectTarget(deps).EnumerateObject())
            foreach (var section in new[] { "runtime", "native" })
                if (lib.Value.TryGetProperty(section, out var files))
                    foreach (var file in files.EnumerateObject()) provided.Add(Path.GetFileNameWithoutExtension(file.Name));
        return provided;
    }

    private static (int Walked, List<string> Missing) WalkReferences(
        string dir, string plugin, HashSet<string> shared, HashSet<string> provided)
    {
        var missing = new List<string>();
        var walked = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { plugin };
        var pending = new Queue<string>([plugin]);
        while (pending.Count > 0)
        {
            var path = Path.Combine(dir, pending.Dequeue() + ".dll");
            if (!File.Exists(path)) continue;
            foreach (var reference in ReferencesOf(path))
            {
                if (shared.Contains(reference) || !walked.Add(reference)) continue;
                if (provided.Contains(reference) && !File.Exists(Path.Combine(dir, reference + ".dll"))) missing.Add(reference);
                pending.Enqueue(reference);
            }
        }

        return (walked.Count, missing);
    }

    private static JsonElement SelectTarget(JsonElement deps) => deps.GetProperty("targets").EnumerateObject()
        .OrderByDescending(p => p.Value.EnumerateObject().Count()).First().Value;

    private static string[] ReferencesOf(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            using var pe = new PEReader(stream);
            if (!pe.HasMetadata) return [];
            var metadata = pe.GetMetadataReader();
            return metadata.AssemblyReferences.Select(h => metadata.GetString(metadata.GetAssemblyReference(h).Name)).ToArray();
        }
        catch (BadImageFormatException ex)
        {
            throw new PackException($"{Path.GetFileName(path)} is not a readable assembly ({ex.Message}), so the layer cannot be verified.");
        }
    }
}
