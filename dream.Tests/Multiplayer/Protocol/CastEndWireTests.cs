using System.Text;
using System.Text.Json;
using OpenTK.Mathematics;
using Xunit;
using Dream.Multiplayer.Protocol;
using Dream.Simulation.Content;
using Dream.Simulation.Players;
using Dream.Simulation.SkillContracts;
using Dream.Simulation.World;

namespace Dream.Tests.Multiplayer.Protocol;

// Protocol v24: the ends, strengthenings and running casts of a server snapshot, and the running
// casts and strengthenings of a join. The reflection serializer is the byte-identity reference.
public class CastEndWireTests
{
    private static readonly JsonSerializerOptions Reference = ProtocolWireOptions.V3;

    private static readonly CastEventDelta Leap = new(
        7, SkillKind.LeapStrike, new Vector3(1.5f, 2f, -3.25f), Vector3.UnitZ, 7f, "skill.leapslam", 40, new Vector3(1.5f, 1f, 3.75f));

    private static ServerSnapshotEnvelope Snapshot() => new(
        5,
        new Dictionary<string, ulong> { ["session-a"] = 3 },
        [],
        default(PlayerInteractionMode),
        null,
        [],
        []);

    private static byte[] Encode<TMessage>(TMessage message, ulong sequence = 1) where TMessage : IProtocolMessage =>
        new TransportJsonCodec().Encode(
            new TransportEnvelope(TransportEnvelope.CurrentProtocolVersion, message.MessageKind, sequence), message);

    private static void AssertPayloadEqualsReference<TMessage>(TMessage message) where TMessage : IProtocolMessage
    {
        System.Buffers.ArrayBufferWriter<byte> payload = new();
        new TransportJsonCodec().EncodePayload(message, payload);
        Assert.Equal(
            Encoding.UTF8.GetString(JsonSerializer.SerializeToUtf8Bytes(message, Reference)),
            Encoding.UTF8.GetString(payload.WrittenSpan));
    }

    private static CastEndDelta RandomEnd(Random random) => new(
        random.Next(int.MinValue, int.MaxValue),
        random.Next(4) == 0 ? ulong.MaxValue : (ulong)random.Next(),
        (ulong)random.Next(),
        (CastEndReason)random.Next(0, 256));

    private static StrengthenDelta RandomStrengthening(Random random) => new(
        random.Next(int.MinValue, int.MaxValue),
        (ulong)random.Next(),
        random.Next(4) == 0 ? ulong.MaxValue : (ulong)random.Next(),
        random.Next(int.MinValue, int.MaxValue));

    [Fact]
    public void Ends_And_Strengthenings_Equal_The_Reference()
    {
        Random random = new(24_2026);
        for (int i = 0; i < 200; i++)
        {
            ServerSnapshotEnvelope snapshot = Snapshot() with
            {
                CastEnds = i % 5 == 0 ? null : Enumerable.Range(0, random.Next(0, 6)).Select(_ => RandomEnd(random)).ToArray(),
                Strengthenings = i % 7 == 0 ? null : Enumerable.Range(0, random.Next(0, 6)).Select(_ => RandomStrengthening(random)).ToArray(),
                RunningCasts = i % 3 == 0 ? null : ServerSnapshotSamples.RandomCastEvents(random, random.Next(0, 4))
            };
            AssertPayloadEqualsReference(new ServerSnapshotMessage(snapshot));
        }
    }

    [Fact]
    public void Each_List_RoundTrips_In_Its_Place()
    {
        CastEndDelta[] ends = [new(7, 40, 45, CastEndReason.Died), new(8, 41, 41, CastEndReason.LeftCombat), new(9, 0, ulong.MaxValue, (CastEndReason)200)];
        StrengthenDelta[] strengthenings = [new(7, 40, 680, 125)];
        ServerSnapshotEnvelope snapshot = Snapshot() with
        {
            CastEvents = [Leap],
            CastEnds = ends,
            Strengthenings = strengthenings,
            RunningCasts = [Leap]
        };

        byte[] bytes = Encode(new ServerSnapshotMessage(snapshot));

        Assert.EndsWith(
            "\"castEvents\":[" + CastJson + "]," +
            "\"castEnds\":[{\"actorId\":7,\"startTick\":40,\"tick\":45,\"reason\":1}," +
            "{\"actorId\":8,\"startTick\":41,\"tick\":41,\"reason\":2}," +
            "{\"actorId\":9,\"startTick\":0,\"tick\":18446744073709551615,\"reason\":200}]," +
            "\"strengthenings\":[{\"actorId\":7,\"startTick\":40,\"endTick\":680,\"percent\":125}]," +
            "\"runningCasts\":[" + CastJson + "]}}}",
            Encoding.UTF8.GetString(bytes),
            StringComparison.Ordinal);
        ServerSnapshotEnvelope decoded = Assert.IsType<ServerSnapshotMessage>(new TransportJsonCodec().Decode(bytes).Message).Snapshot;
        Assert.Equal([Leap], decoded.CastEvents!);
        Assert.Equal(ends, decoded.CastEnds!);
        Assert.Equal(strengthenings, decoded.Strengthenings!);
        Assert.Equal([Leap], decoded.RunningCasts!);
    }

    private const string CastJson =
        "{\"actorId\":7,\"kind\":4,\"origin\":{\"x\":1.5,\"y\":2,\"z\":-3.25},\"direction\":{\"x\":0,\"y\":0,\"z\":1},\"range\":7," +
        "\"skillKey\":\"skill.leapslam\",\"startTick\":40,\"target\":{\"x\":1.5,\"y\":1,\"z\":3.75}}";

    [Fact]
    public void Absent_And_Empty_Lists_Decode_As_Sent()
    {
        byte[] absent = Encode(new ServerSnapshotMessage(Snapshot()));
        byte[] empty = Encode(new ServerSnapshotMessage(Snapshot() with { CastEnds = [], Strengthenings = [], RunningCasts = [] }));

        ServerSnapshotEnvelope none = Assert.IsType<ServerSnapshotMessage>(new TransportJsonCodec().Decode(absent).Message).Snapshot;
        Assert.Null(none.CastEnds);
        Assert.Null(none.Strengthenings);
        Assert.Null(none.RunningCasts);
        Assert.Contains("\"castEnds\":[],\"strengthenings\":[],\"runningCasts\":[]", Encoding.UTF8.GetString(empty), StringComparison.Ordinal);
        ServerSnapshotEnvelope nothing = Assert.IsType<ServerSnapshotMessage>(new TransportJsonCodec().Decode(empty).Message).Snapshot;
        Assert.Empty(nothing.CastEnds!);
        Assert.Empty(nothing.Strengthenings!);
        Assert.Empty(nothing.RunningCasts!);
    }

    [Fact]
    public void A_Join_Carries_Running_Casts_And_Strengthenings()
    {
        JoinAcceptedMessage join = new(
            "session-a", 101, 50, null, RunningCasts: [Leap], Strengthenings: [new StrengthenDelta(7, 40, 680, 125)]);

        AssertPayloadEqualsReference(join);
        JoinAcceptedMessage decoded = Assert.IsType<JoinAcceptedMessage>(new TransportJsonCodec().Decode(Encode(join)).Message);
        Assert.Equal(join.RunningCasts, decoded.RunningCasts);
        Assert.Equal(join.Strengthenings, decoded.Strengthenings);
    }

    // The literals are what version 23 sent, with the digit changed.
    [Fact]
    public void Without_Casts_Only_The_Digit_Differs()
    {
        Assert.Equal(
            """{"protocolVersion":24,"messageKind":"server.snapshot","sequence":9,"payload":{"snapshot":{"serverTick":5,"lastAcceptedCommandSequences":{"session-a":3},"actors":[],"interactionMode":0,"worldMutations":[],"damageEvents":[],"worldChecksumSequence":0}}}""",
            Encoding.UTF8.GetString(Encode(new ServerSnapshotMessage(Snapshot()), 9)));
        Assert.Equal(
            """{"protocolVersion":24,"messageKind":"server.join-accepted","sequence":1,"payload":{"sessionId":"session-a","actorId":101,"currentServerTick":22}}""",
            Encoding.UTF8.GetString(Encode(new JoinAcceptedMessage("session-a", 101, 22, null))));
    }
}
