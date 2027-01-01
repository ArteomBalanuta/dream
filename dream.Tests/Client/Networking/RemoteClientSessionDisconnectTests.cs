using Dream.Client.Networking;
using Dream.Multiplayer.Protocol;
using Dream.Multiplayer.Sessions;
using Dream.Multiplayer.Transport;
using Dream.Simulation.Players;
using Xunit;

namespace Dream.Tests.Client.Networking;

// A session that reads as disconnected already says why: owners read DisconnectReason as soon as
// IsConnected turns false.
public class RemoteClientSessionDisconnectTests
{
    private const string ServerClosedReason = "Connection lost: the server closed the connection.";

    [Fact]
    public async Task ProcessInboundOnceAsync_WhenTheServerClosed_HasTheReasonOnReturn()
    {
        await using RemoteClientSession session = CreateSession(new ClosedConnection());

        Assert.False(await session.ProcessInboundOnceAsync());

        Assert.False(session.IsConnected);
        Assert.Equal(ServerClosedReason, session.DisconnectReason);
    }

    [Fact]
    public async Task ProcessInboundOnceAsync_WhenTheReceiveWasCancelled_GivesNoReason()
    {
        await using RemoteClientSession session = CreateSession(new ClosedConnection());

        Assert.False(await session.ProcessInboundOnceAsync(new CancellationToken(canceled: true)));

        Assert.False(session.IsConnected);
        Assert.Null(session.DisconnectReason);
    }

    [Fact]
    public async Task ProcessInboundOnceAsync_KeepsTheFirstReason()
    {
        await using RemoteClientSession session = CreateSession(new ClosedConnection());
        session.EndSessionWithReason("World not supported.", RemoteClientSession.UnsupportedWorldLogEvent);

        Assert.False(await session.ProcessInboundOnceAsync());

        Assert.Equal("World not supported.", session.DisconnectReason);
    }

    [Fact]
    public async Task FailedSend_IsStillConnectedWhileTheReasonIsRecorded()
    {
        ObservingException failure = new();
        await using RemoteClientSession session = CreateSession(new FailingSendConnection(failure));
        failure.Session = session;

        session.QueueCommandFrame(new PlayerCommandFrame(
            new PlayerSessionId("session-a"),
            1,
            PlayerModeSwitchIntent.None,
            new PlayerMoveIntent(1f, 0f, 0f),
            PlayerLookIntent.None,
            PrimaryUsePressed: false));

        bool connectedWhenTheReasonWasBuilt = await failure.FirstRead.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.True(connectedWhenTheReasonWasBuilt, "IsConnected turned false before the reason was recorded");
    }

    private static RemoteClientSession CreateSession(ITransportConnection connection)
    {
        return new RemoteClientSession(
            connection,
            new TransportJsonCodec(),
            new LengthPrefixedMessageFramer(),
            new RemoteClientOptions("127.0.0.1", 5057, "session-a", "player-a", "player-a"));
    }

    // The send loop reads Message to build the reason, which shows what the session says at that moment.
    private sealed class ObservingException : IOException
    {
        public RemoteClientSession? Session { get; set; }

        public TaskCompletionSource<bool> FirstRead { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override string Message
        {
            get
            {
                FirstRead.TrySetResult(Session!.IsConnected);
                return "broken pipe";
            }
        }
    }

    private class ClosedConnection : ITransportConnection
    {
        public string ConnectionId => "closed";

        public virtual ValueTask SendAsync(ReadOnlyMemory<byte> payload, CancellationToken cancellationToken = default)
        {
            return ValueTask.CompletedTask;
        }

        public ValueTask<int> ReceiveAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            return ValueTask.FromResult(0);
        }

        public ValueTask DisposeAsync()
        {
            return ValueTask.CompletedTask;
        }
    }

    private sealed class FailingSendConnection(Exception failure) : ClosedConnection
    {
        public override ValueTask SendAsync(ReadOnlyMemory<byte> payload, CancellationToken cancellationToken = default)
        {
            return ValueTask.FromException(failure);
        }
    }
}
