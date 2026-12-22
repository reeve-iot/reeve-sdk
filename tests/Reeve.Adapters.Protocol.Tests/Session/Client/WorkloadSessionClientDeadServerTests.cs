using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Threading.Channels;
using AwesomeAssertions;
using Microsoft.Extensions.Time.Testing;
using Reeve.Adapters.Protocol.Session;
using Reeve.Adapters.Protocol.Session.Client;
using Xunit;

namespace Reeve.Adapters.Protocol.Tests.Session.Client;

public sealed class WorkloadSessionClientDeadServerTests
{
    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(30);
    private readonly TimerSignallingTime time = new();
    private readonly FailureObserver observer = new();

    [Fact]
    public async Task A_connect_that_hangs_is_given_up_after_five_seconds_and_tried_again()
    {
        using var server = new TcpListener(IPAddress.Loopback, 0);
        server.Start();
        var url = new Uri($"ws://127.0.0.1:{((IPEndPoint)server.LocalEndpoint).Port}");
        await using var session = Run(url, new ClientWebSocketTransportFactory(url, "rwt_test-token"));

        using var first = await server.AcceptTcpClientAsync().WaitAsync(TestTimeout);
        await time.TimerStartedAsync(TimeSpan.FromSeconds(5));
        time.Advance(TimeSpan.FromSeconds(5));

        using var second = await server.AcceptTcpClientAsync().WaitAsync(TestTimeout);
        observer.ConnectFailures.Should().ContainSingle().Which.Should().BeOfType<TimeoutException>();
    }

    [Theory]
    [InlineData(25, 60)]
    [InlineData(45, 90)]
    public async Task A_server_that_goes_silent_is_dropped_without_a_close_and_the_client_reconnects(int heartbeatSeconds, int silenceSeconds)
    {
        var server = new ScriptedServer(heartbeatSeconds);
        await using var session = Run(ScriptedServer.Url, server);
        var silent = await server.NextConnectionAsync();

        await time.TimerStartedAsync(TimeSpan.FromSeconds(silenceSeconds));
        time.Advance(TimeSpan.FromSeconds(silenceSeconds));

        await server.NextConnectionAsync();
        silent.Closed.Should().BeFalse();
        silent.Disposed.Should().BeTrue();
        observer.SessionFaults.Should().ContainSingle().Which.Should().BeOfType<TimeoutException>();
        observer.ReconnectAttempts.Should().Equal(1);
    }

    [Fact]
    public async Task A_server_that_only_sends_heartbeats_keeps_its_session()
    {
        var server = new ScriptedServer(heartbeatSeconds: 25);
        await using var session = Run(ScriptedServer.Url, server);
        var connection = await server.NextConnectionAsync();
        await time.TimerStartedAsync(TimeSpan.FromSeconds(60));

        for (var beat = 0; beat < 10; beat++)
        {
            time.Advance(TimeSpan.FromSeconds(25));
            connection.Send(SessionProtocol.CreateHeartbeat());
            await time.TimerStartedAsync(TimeSpan.FromSeconds(60));
        }

        connection.Disposed.Should().BeFalse();
        observer.SessionFaults.Should().BeEmpty();
        observer.ReconnectAttempts.Should().BeEmpty();
    }

    private RunningSession Run(Uri url, IWorkloadClientTransportFactory transports)
    {
        var options = new WorkloadSessionOptions
        {
            GatewayUrl = url,
            WorkloadToken = "rwt_test-token",
            InstanceId = Guid.NewGuid().ToString(),
            AppVersion = "1.0.0",
            SpecHash = "sha256:deadbeef",
            Time = time
        };
        return new RunningSession(new WorkloadSessionClient(
            options,
            transports,
            new TestSessionOwner(),
            observer,
            delay: (_, _) => Task.CompletedTask,
            heartbeatDelay: (_, token) => Task.Delay(Timeout.InfiniteTimeSpan, token)));
    }

    private sealed class RunningSession : IAsyncDisposable
    {
        private readonly WorkloadSessionClient client;
        private readonly CancellationTokenSource stop = new();
        private readonly Task run;

        public RunningSession(WorkloadSessionClient client)
        {
            this.client = client;
            run = client.RunAsync(stop.Token);
        }

        public async ValueTask DisposeAsync()
        {
            await stop.CancelAsync();
            await run.WaitAsync(TestTimeout);
            await client.DisposeAsync();
            stop.Dispose();
        }
    }

    private sealed class TimerSignallingTime : FakeTimeProvider
    {
        private readonly Channel<TimeSpan> started = Channel.CreateUnbounded<TimeSpan>();

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = base.CreateTimer(callback, state, dueTime, period);
            started.Writer.TryWrite(dueTime);
            return timer;
        }

        public async Task TimerStartedAsync(TimeSpan dueTime)
        {
            using var timeout = new CancellationTokenSource(TestTimeout);
            while (await started.Reader.ReadAsync(timeout.Token) != dueTime)
            {
            }
        }
    }

    private sealed class FailureObserver : IWorkloadSessionObserver
    {
        public ConcurrentQueue<Exception> ConnectFailures { get; } = new();

        public ConcurrentQueue<Exception> SessionFaults { get; } = new();

        public ConcurrentQueue<int> ReconnectAttempts { get; } = new();

        public void OnConnectFailed(Exception exception) => ConnectFailures.Enqueue(exception);

        public void OnSessionFaulted(Exception exception) => SessionFaults.Enqueue(exception);

        public void OnReconnectScheduled(int attempt, TimeSpan delay) => ReconnectAttempts.Enqueue(attempt);
    }

    private sealed class ScriptedServer(int heartbeatSeconds) : IWorkloadClientTransportFactory
    {
        private readonly Channel<ScriptedConnection> connections = Channel.CreateUnbounded<ScriptedConnection>();

        public static Uri Url { get; } = new("ws://in-memory/ws/workloads/test");

        public IWorkloadClientTransport Create()
        {
            var connection = new ScriptedConnection();
            connection.Send(SessionProtocol.CreateHelloAck(new HelloAckFrame(new ProtocolRange("1", "1"), heartbeatSeconds)));
            connections.Writer.TryWrite(connection);
            return connection;
        }

        public Task<ScriptedConnection> NextConnectionAsync() => connections.Reader.ReadAsync().AsTask().WaitAsync(TestTimeout);
    }

    private sealed class ScriptedConnection : IWorkloadClientTransport
    {
        private readonly Channel<byte[]> frames = Channel.CreateUnbounded<byte[]>();

        public bool Closed { get; private set; }

        public bool Disposed { get; private set; }

        public void Send(SessionEnvelope envelope) => frames.Writer.TryWrite(SessionProtocol.SerializeToUtf8Bytes(envelope));

        public Task ConnectAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task SendAsync(ReadOnlyMemory<byte> utf8Frame, CancellationToken cancellationToken) => Task.CompletedTask;

        public async Task<byte[]?> ReceiveAsync(CancellationToken cancellationToken) => await frames.Reader.ReadAsync(cancellationToken);

        public Task CloseAsync(WebSocketCloseStatus status, string reason, CancellationToken cancellationToken)
        {
            Closed = true;
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync()
        {
            Disposed = true;
            return ValueTask.CompletedTask;
        }
    }
}
