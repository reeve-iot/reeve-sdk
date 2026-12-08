namespace Reeve.PluginObservation;

internal sealed class ObserveEffectException(string member) : InvalidOperationException(
    $"{member} causes an effect the owner's ingestor already caused; a replica's observer must apply state and stop.");

internal sealed class ObserveEffects(bool refuse)
{
    private string? _first;

    public string? First => Volatile.Read(ref _first);

    public T Effect<T>(string member, T answer)
    {
        if (!refuse) return answer;
        Interlocked.CompareExchange(ref _first, member, null);
        throw new ObserveEffectException(member);
    }

    public void Effect(string member) => Effect(member, 0);

    public Task EffectTask(string member) => Effect(member, Task.CompletedTask);

    public Task<T> EffectTask<T>(string member, T answer) => Effect(member, Task.FromResult(answer));

    public ValueTask EffectValueTask(string member) => Effect(member, ValueTask.CompletedTask);

    public ValueTask<T> EffectValueTask<T>(string member, T answer)
    {
        Effect(member, 0);
        return ValueTask.FromResult(answer);
    }
}
