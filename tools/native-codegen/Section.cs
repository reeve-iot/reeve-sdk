namespace Reeve.NativeCodegen;

internal static class Section
{
    public static string Replace(string text, string start, string end, string content)
    {
        var from = text.IndexOf(start, StringComparison.Ordinal);
        var to = text.IndexOf(end, StringComparison.Ordinal);
        if (from < 0 || to < from)
        {
            throw new InvalidOperationException($"The markers `{start}` and `{end}` are missing. Put them back where the generated part belongs.");
        }

        return $"{text[..(from + start.Length)]}\n\n{content}\n{text[to..]}";
    }
}
