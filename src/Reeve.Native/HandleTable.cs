using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;

namespace Reeve.Native;

internal sealed class HandleTable<T>
    where T : class
{
    private readonly ConcurrentDictionary<nint, T> entries = new();
    private long next;

    public nint Add(T value)
    {
        var handle = (nint)Interlocked.Increment(ref next);
        entries[handle] = value;
        return handle;
    }

    public bool TryGet(nint handle, [NotNullWhen(true)] out T? value) => entries.TryGetValue(handle, out value);

    public bool TryRemove(nint handle, [NotNullWhen(true)] out T? value) => entries.TryRemove(handle, out value);
}
