using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Dream.Server;
using Dream.Tests.Utilities;

namespace Dream.Tests.Acceptance.NewSkills.Support.Saves;

// A peer that greets the server in another protocol version, written as bytes: a length of four bytes and the envelope.
// Reason is null when the server sent no rejection; Closed tells whether it ended the connection.
internal sealed record PeerReply(string? Reason, bool Closed);

internal static class OtherPeer
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

    public static PeerReply Greet(Arena arena, int version) => GreetAsync(arena, version).GetAwaiter().GetResult();

    private static async Task<PeerReply> GreetAsync(Arena arena, int version)
    {
        Task<ServerConnection> accept = arena.Server.Service.AcceptOnThreadPoolAsync();
        using TcpClient peer = new();
        await peer.ConnectAsync(IPAddress.Loopback, arena.Server.Port);
        await accept.WaitAsync(Limit);
        byte[] hello = Encoding.UTF8.GetBytes(
            $"{{\"protocolVersion\":{version},\"messageKind\":\"client.hello\",\"sequence\":1,\"payload\":{{\"clientName\":\"other\"}}}}");
        byte[] framed = new byte[4 + hello.Length];
        BinaryPrimitives.WriteInt32LittleEndian(framed, hello.Length);
        hello.CopyTo(framed, 4);
        NetworkStream stream = peer.GetStream();
        await stream.WriteAsync(framed);

        using MemoryStream received = new();
        byte[] buffer = new byte[4096];
        bool closed = false;
        using CancellationTokenSource timeout = new(Limit);
        try
        {
            int read;
            while ((read = await stream.ReadAsync(buffer, timeout.Token)) > 0)
            {
                received.Write(buffer, 0, read);
            }

            closed = true;
        }
        catch (IOException)
        {
            // A reset is a close too.
            closed = true;
        }
        catch (OperationCanceledException)
        {
        }

        return new PeerReply(Rejection(received.ToArray()), closed);
    }

    private static string? Rejection(ReadOnlySpan<byte> bytes)
    {
        while (bytes.Length >= 4)
        {
            int length = BinaryPrimitives.ReadInt32LittleEndian(bytes);
            if (length < 0 || length > bytes.Length - 4)
            {
                return null;
            }

            if (length > 0)
            {
                using JsonDocument envelope = JsonDocument.Parse(bytes.Slice(4, length).ToArray());
                if (envelope.RootElement.GetProperty("messageKind").GetString() == "server.join-rejected")
                {
                    return envelope.RootElement.GetProperty("payload").GetProperty("reason").GetString();
                }
            }

            bytes = bytes[(4 + length)..];
        }

        return null;
    }
}
