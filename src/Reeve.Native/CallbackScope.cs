namespace Reeve.Native;

internal readonly ref struct CallbackScope
{
    [ThreadStatic]
    private static int depth;

    public static bool IsActive => depth > 0;

    public static CallbackScope Enter()
    {
        depth++;
        return default;
    }

    public void Dispose() => depth--;
}
