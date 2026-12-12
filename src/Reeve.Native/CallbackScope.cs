namespace Reeve.Native;

internal static class CallbackScope
{
    [ThreadStatic]
    private static int depth;

    public static bool IsActive => depth > 0;

    public static void Enter() => depth++;

    public static void Exit() => depth--;
}
