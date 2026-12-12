using Reeve.Adapters.Protocol;

namespace Reeve.Native;

internal sealed class PendingCommand(Guid correlationId)
{
    private readonly TaskCompletionSource<AdapterCommandResponse> response =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task<AdapterCommandResponse> Response => response.Task;

    public void Complete(AdapterCommandResponse answer) =>
        response.TrySetResult(answer with { CorrelationId = correlationId });

    public void Abandon() => response.TrySetCanceled();
}
