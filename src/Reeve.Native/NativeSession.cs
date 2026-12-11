using System.Text.Json;
using Reeve.Adapters.Protocol;
using Reeve.Adapters.Protocol.Session;
using Reeve.Adapters.Protocol.Session.Client;

namespace Reeve.Native;

internal sealed class NativeSession : IWorkloadSessionOwner, IWorkloadSessionObserver
{
    private readonly NativeSessionCallbacks callbacks;
    private readonly WorkloadSessionClient client;
    private readonly CancellationTokenSource stopping = new();
    private readonly Lock gate = new();
    private Task? running;
    private bool stopped;

    public NativeSession(WorkloadSessionOptions options, NativeSessionCallbacks callbacks)
    {
        this.callbacks = callbacks;
        client = new WorkloadSessionClient(
            options,
            new ClientWebSocketTransportFactory(options.GatewayUrl, options.WorkloadToken),
            this,
            this);
    }

    public WorkloadSessionClient Client => client;

    public int Start()
    {
        lock (gate)
        {
            if (stopped)
            {
                return LastError.Set(NativeStatus.InvalidState, "The session was stopped; create a new session to connect again.");
            }

            if (running is not null)
            {
                return LastError.Set(NativeStatus.InvalidState, "The session is already started.");
            }

            running = Task.Run(() => client.RunAsync(stopping.Token), stopping.Token);
        }

        return NativeStatus.Ok;
    }

    public void Stop()
    {
        Task? run;
        lock (gate)
        {
            if (stopped)
            {
                return;
            }

            stopped = true;
            run = running;
        }

        stopping.Cancel();
        try
        {
            run?.GetAwaiter().GetResult();
        }
        catch (OperationCanceledException)
        {
        }

        client.DisposeAsync().AsTask().GetAwaiter().GetResult();
        stopping.Dispose();
    }

    public unsafe ValueTask<SnapshotPayload> BuildSnapshotAsync(CancellationToken cancellationToken)
    {
        var reply = new SnapshotReply();
        var handle = NativeHandles.Replies.Add(reply);
        try
        {
            CallbackScope.Enter();
            try
            {
                callbacks.BuildSnapshot(callbacks.UserData, handle);
            }
            finally
            {
                CallbackScope.Exit();
            }
        }
        finally
        {
            NativeHandles.Replies.TryRemove(handle, out _);
        }

        return reply.Snapshot is { } snapshot
            ? ValueTask.FromResult(snapshot)
            : throw new InvalidOperationException("The build_snapshot callback returned without calling reeve_reply_snapshot.");
    }

    public async ValueTask<AdapterCommandResponse> HandleCommandAsync(AdapterCommand command, CancellationToken cancellationToken)
    {
        var pending = new PendingCommand(command.CorrelationId);
        var handle = NativeHandles.Commands.Add(pending);
        using var abandon = cancellationToken.Register(pending.Abandon);
        InvokeCommandCallback(command, handle);
        return await pending.Response.ConfigureAwait(false);
    }

    private unsafe void InvokeCommandCallback(AdapterCommand command, nint handle)
    {
        var json = Utf8Text.NullTerminated(JsonSerializer.SerializeToUtf8Bytes(command, AdapterProtocolJsonContext.Default.AdapterCommand));
        fixed (byte* text = json)
        {
            CallbackScope.Enter();
            try
            {
                callbacks.HandleCommand(callbacks.UserData, text, handle);
            }
            finally
            {
                CallbackScope.Exit();
            }
        }
    }

    void IWorkloadSessionObserver.OnSessionEstablished() => Raise(NativeEvent.SessionEstablished, null);

    void IWorkloadSessionObserver.OnSnapshotSent(SnapshotPayload snapshot) =>
        Raise(NativeEvent.SnapshotSent, $"{snapshot.Devices.Count} devices, {snapshot.States.Count} states");

    void IWorkloadSessionObserver.OnConnectFailed(Exception exception) => Raise(NativeEvent.ConnectFailed, exception.Message);

    void IWorkloadSessionObserver.OnSessionFaulted(Exception exception) => Raise(NativeEvent.SessionFaulted, exception.Message);

    void IWorkloadSessionObserver.OnReconnectScheduled(int attempt, TimeSpan delay) =>
        Raise(NativeEvent.ReconnectScheduled, $"attempt {attempt} in {(long)delay.TotalMilliseconds} ms");

    void IWorkloadSessionObserver.OnReauthRequested(string? reason) => Raise(NativeEvent.ReauthRequested, reason);

    void IWorkloadSessionObserver.OnServerClose(string? reason) => Raise(NativeEvent.ServerClosed, reason);

    void IWorkloadSessionObserver.OnPreHandshakeFrameDropped(SessionFrameType type, string? messageId) =>
        Raise(NativeEvent.PreHandshakeFrameDropped, $"{type} {messageId}");

    private unsafe void Raise(int kind, string? detail)
    {
        if (callbacks.OnEvent == null)
        {
            return;
        }

        if (detail is null)
        {
            CallbackScope.Enter();
            try
            {
                callbacks.OnEvent(callbacks.UserData, kind, null);
            }
            finally
            {
                CallbackScope.Exit();
            }

            return;
        }

        var text = Utf8Text.NullTerminated(System.Text.Encoding.UTF8.GetBytes(detail));
        fixed (byte* pointer = text)
        {
            CallbackScope.Enter();
            try
            {
                callbacks.OnEvent(callbacks.UserData, kind, pointer);
            }
            finally
            {
                CallbackScope.Exit();
            }
        }
    }
}
