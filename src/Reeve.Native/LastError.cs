using System.Runtime.InteropServices;

namespace Reeve.Native;

internal static unsafe class LastError
{
    [ThreadStatic]
    private static nint message;

    public static byte* Current => (byte*)message;

    public static void Clear()
    {
        if (message != 0)
        {
            NativeMemory.Free((void*)message);
            message = 0;
        }
    }

    public static int Set(int status, string text)
    {
        Clear();
        message = (nint)Utf8Text.Allocate(text);
        return status;
    }
}
