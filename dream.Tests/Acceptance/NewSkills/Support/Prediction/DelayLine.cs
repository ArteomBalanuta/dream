using System.Net;
using System.Net.Sockets;

namespace Dream.Tests.Acceptance.NewSkills.Support.Prediction;

// A wire between one client and the server that holds every byte for a number of steps, in both directions. A step is
// one call of Advance, so the delay is counted in ticks and not in time: 4 ticks each way are 125 ms there and back.
internal sealed class DelayLine : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly Way _toServer = new();
    private readonly Way _toClient = new();
    private readonly List<TcpClient> _ends = [];
    private long _step;

    public DelayLine(int serverPort)
    {
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _ = Task.Factory.StartNew(() => Accept(serverPort), TaskCreationOptions.LongRunning);
    }

    public int Port { get; }

    // 0 until it is set: passed on at once. What is under way keeps its own delay.
    public int TicksEachWay { get; set; }

    // One step on: what has waited long enough is passed on, in order.
    public void Advance()
    {
        long now = Interlocked.Increment(ref _step);
        _toServer.Release(now);
        _toClient.Release(now);
    }

    public void Dispose()
    {
        _listener.Stop();
        lock (_ends)
        {
            _ends.ForEach(end => end.Dispose());
        }
    }

    private void Accept(int serverPort)
    {
        try
        {
            TcpClient client = _listener.AcceptTcpClient();
            TcpClient server = new() { NoDelay = true };
            client.NoDelay = true;
            lock (_ends)
            {
                _ends.AddRange([client, server]);
            }

            server.Connect(IPAddress.Loopback, serverPort);
            _toServer.Target = server.GetStream();
            _toClient.Target = client.GetStream();
            _ = Task.Factory.StartNew(() => Read(server.GetStream(), _toClient), TaskCreationOptions.LongRunning);
            Read(client.GetStream(), _toServer);
        }
        catch (Exception ex) when (ex is SocketException or IOException or ObjectDisposedException or InvalidOperationException)
        {
            // The test is over.
        }
    }

    private void Read(NetworkStream from, Way way)
    {
        byte[] chunk = new byte[16 * 1024];
        try
        {
            while (from.Read(chunk) is int read and > 0)
            {
                way.Add(chunk[..read], Interlocked.Read(ref _step) + TicksEachWay, passOn: TicksEachWay == 0);
            }
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException)
        {
        }
    }

    private sealed class Way
    {
        private readonly Queue<(byte[] Bytes, long Due)> _held = new();

        public NetworkStream? Target { get; set; }

        public void Add(byte[] bytes, long due, bool passOn)
        {
            lock (_held)
            {
                _held.Enqueue((bytes, due));
                if (passOn)
                {
                    Release(due);
                }
            }
        }

        public void Release(long now)
        {
            lock (_held)
            {
                while (_held.TryPeek(out (byte[] Bytes, long Due) next) && next.Due <= now)
                {
                    try
                    {
                        Target!.Write(next.Bytes);
                    }
                    catch (Exception ex) when (ex is IOException or ObjectDisposedException)
                    {
                        // The other end has closed; what was under way is lost, as on a real line.
                    }

                    _held.Dequeue();
                }
            }
        }
    }
}
