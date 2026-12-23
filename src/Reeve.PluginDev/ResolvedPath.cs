namespace Reeve.PluginDev;

internal static class ResolvedPath
{
    private const int MostLinks = 40;

    private static readonly char[] Separators = [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar];

    private static readonly StringComparison Comparison =
        OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

    public static string Of(string path)
    {
        var full = Path.GetFullPath(path);
        var resolved = Path.GetPathRoot(full)!;
        var pending = new Stack<string>();
        Push(pending, full[resolved.Length..]);
        var links = 0;
        while (pending.TryPop(out var name))
        {
            if (name == ".") continue;
            if (name == "..")
            {
                resolved = Path.GetDirectoryName(resolved) ?? resolved;
                continue;
            }

            var entry = Path.Combine(resolved, name);
            if (new FileInfo(entry).LinkTarget is not { } target)
            {
                resolved = entry;
                continue;
            }

            if (++links > MostLinks)
                throw new NativeBuildException($"The path {path} leads through more than {MostLinks} symbolic links.");
            var root = Path.GetPathRoot(target)!;
            if (root.Length > 0) resolved = root;
            Push(pending, target[root.Length..]);
        }
        return resolved;
    }

    public static bool Holds(string directory, string path) =>
        string.Equals(directory, path, Comparison)
        || path.StartsWith(Path.EndsInDirectorySeparator(directory) ? directory : directory + Path.DirectorySeparatorChar, Comparison);

    private static void Push(Stack<string> pending, string path)
    {
        foreach (var name in path.Split(Separators, StringSplitOptions.RemoveEmptyEntries).Reverse())
            pending.Push(name);
    }
}
