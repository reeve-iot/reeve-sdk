using System.Runtime.InteropServices;
using System.Text;

namespace Reeve.Native;

internal static unsafe class Utf8Text
{
    public static byte* Allocate(string text)
    {
        var count = Encoding.UTF8.GetByteCount(text);
        var buffer = (byte*)NativeMemory.Alloc((nuint)count + 1);
        Encoding.UTF8.GetBytes(text, new Span<byte>(buffer, count));
        buffer[count] = 0;
        return buffer;
    }

    public static byte[] NullTerminated(ReadOnlySpan<byte> utf8)
    {
        var buffer = new byte[utf8.Length + 1];
        utf8.CopyTo(buffer);
        return buffer;
    }

    public static ReadOnlySpan<byte> Span(byte* text) => MemoryMarshal.CreateReadOnlySpanFromNullTerminated(text);

    public static bool TryRead(byte* text, out string value)
    {
        value = string.Empty;
        if (text == null)
        {
            return false;
        }

        var span = Span(text);
        if (!System.Text.Unicode.Utf8.IsValid(span))
        {
            return false;
        }

        value = Encoding.UTF8.GetString(span);
        return true;
    }
}
