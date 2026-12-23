namespace Reeve.PluginDev;

internal static class CommandLineArgs
{
    public static IReadOnlyDictionary<string, string> Parse(string[] args)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, value) in Options(args)) result[key] = value;
        return result;
    }

    public static IReadOnlyList<string> All(string[] args, string key) =>
        [.. Options(args).Where(option => option.Key.Equals(key, StringComparison.OrdinalIgnoreCase)).Select(option => option.Value)];

    private static IEnumerable<(string Key, string Value)> Options(string[] args)
    {
        var i = 0;
        while (i < args.Length)
        {
            var a = args[i++];
            if (!a.StartsWith("--", StringComparison.Ordinal)) continue;
            var key = a[2..];
            if (key.Contains('='))
            {
                var idx = key.IndexOf('=');
                yield return (key[..idx], key[(idx + 1)..]);
            }
            else if (i < args.Length && !args[i].StartsWith("--", StringComparison.Ordinal))
            {
                yield return (key, args[i]);
                i++;
            }
            else
            {
                yield return (key, "true");
            }
        }
    }

    public static bool IsHelp(string[] args) => args is ["--help"] or ["-h"] or ["help"];

    public static string Require(this IReadOnlyDictionary<string, string> args, string key)
    {
        if (!args.TryGetValue(key, out var value) || string.IsNullOrEmpty(value))
        {
            throw new MissingArgumentException(key);
        }
        return value;
    }
}

internal sealed class MissingArgumentException(string argument) : ArgumentException($"Missing required --{argument} argument.");
