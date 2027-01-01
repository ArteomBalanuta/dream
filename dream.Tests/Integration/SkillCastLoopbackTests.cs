using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using OpenTK.Mathematics;
using Xunit;
using Dream.Multiplayer.Protocol;
using Dream.Multiplayer.Sessions;
using Dream.Multiplayer.Transport;
using Dream.Server;
using Dream.Simulation.Enemies;
using Dream.Simulation.Players;
using Dream.Simulation.Runtime;
using Dream.Simulation.SkillContracts;
using Dream.Simulation.World;
using Dream.Tests.Multiplayer.Protocol;
using Dream.Tests.Server.Persistence.Migrations;
using Dream.Tests.Simulation.Runtime;
using Dream.Tests.Utilities;

namespace Dream.Tests.Integration;

// The eight new skills over a real connection: what the caster asks for, and what other clients are told. The
// requests are sent as messages with their aim. Server and clients are stepped by hand.
public sealed class SkillCastLoopbackTests
{
    private const string Cry = "skill.war-cry";
    private static readonly Vector3 Start = new(14.5f, 1.5f, 23.5f);
    private static readonly Vector3 Ahead = Vector3.UnitX;

    // One server for each skill, so that no test comes near the gate's limit for a single one. Along and aside
    // of the way of the cast is where the skill reaches a wolf.
    [Theory]
    [InlineData("skill.whirlwind", 2f, 0f)]
    [InlineData("skill.leap-slam", 3f, 1.5f)]
    [InlineData("skill.ground-slam", 4f, 0.8f)]
    [InlineData("skill.dash-strike", 2.5f, 0.8f)]
    [InlineData("skill.multishot", 3f, 0f)]
    [InlineData("skill.falling-star", 3f, 0f)]
    [InlineData("skill.frost-nova", 2f, 0f)]
    public async Task A_Skill_Is_Cast_Hits_And_Is_Shown_To_A_Second_Client(string key, float along, float aside)
    {
        await using Table table = await Table.StartAsync();
        await table.ResetAsync();
        int caster = M4AKit.Target(table.Server, table.Caster.SessionId).ActorId;
        int wolf = table.Wolf(along, aside);
        int from = table.Watcher.Applied.Count;

        await table.CastAsync(key);
        await table.StepAsync(60);

        CastEventDelta started = Assert.Single(table.Seen(from).SelectMany(snapshot => snapshot.CastEvents ?? []));
        Assert.Equal((key, caster), (started.SkillKey, started.ActorId));
        Assert.Contains(
            table.Seen(from).SelectMany(snapshot => snapshot.DamageEvents ?? []), damage => damage.ActorId == wolf);
    }

    [Fact]
    public async Task A_War_Cry_Is_Cast_And_Its_Strengthening_Is_Shown_To_A_Second_Client()
    {
        await using Table table = await Table.StartAsync();
        await table.ResetAsync();
        int caster = M4AKit.Target(table.Server, table.Caster.SessionId).ActorId;
        int from = table.Watcher.Applied.Count;

        await table.CastAsync(Cry);
        await table.StepAsync(30);

        CastEventDelta shout = Assert.Single(table.Seen(from).SelectMany(snapshot => snapshot.CastEvents ?? []));
        Assert.Equal((Cry, caster), (shout.SkillKey, shout.ActorId));
        StrengthenDelta strengthening = Assert.Single(table.Seen(from).SelectMany(snapshot => snapshot.Strengthenings ?? []));
        Assert.Equal((caster, 25, 640UL), (strengthening.ActorId, strengthening.Percent, strengthening.EndTick - strengthening.StartTick));
        Assert.Equal(shout.StartTick + 14, strengthening.StartTick);
    }

    [Fact]
    public async Task A_Refusal_Comes_With_Its_Reason()
    {
        await using Table table = await Table.StartAsync();
        await table.ResetAsync();

        ServerActionMessage refused = await table.ActAsync(
            new SkillUseIntent("skill.falling-star", Ahead, table.Feet + (Ahead * 60f)));

        Assert.False(refused.Result.Accepted);
        Assert.Equal(CastChecks.Say(CastRefusal.OutOfRange), refused.Result.Rejection?.Reason);
    }

    [Fact]
    public async Task A_Second_Client_Sees_A_Cast_Cut_Short()
    {
        await using Table table = await Table.StartAsync();
        await table.ResetAsync();
        int from = table.Watcher.Applied.Count;
        await table.CastAsync("skill.ground-slam");

        // The caster leaves Combat mode before the wave is let go.
        await table.StepAsync(1, casterMode: PlayerInteractionMode.Building);
        await table.StepAsync(5, casterMode: PlayerInteractionMode.Building);

        CastEventDelta started = Assert.Single(table.Seen(from).SelectMany(snapshot => snapshot.CastEvents ?? []));
        CastEndDelta ended = Assert.Single(table.Seen(from).SelectMany(snapshot => snapshot.CastEnds ?? []));
        Assert.Equal((started.ActorId, started.StartTick, CastEndReason.LeftCombat), (ended.ActorId, ended.StartTick, ended.Reason));
    }

    [Fact]
    public async Task A_Third_Client_Who_Joins_In_The_Middle_Is_Told_What_Runs()
    {
        await using Table table = await Table.StartAsync();
        await table.ResetAsync();
        await table.CastAsync(Cry);
        // Past the shout's own cast, so that only the next one is still running at the join.
        await table.StepAsync(90);
        Assert.Null(table.Server.Runtime.CaptureRunningCasts());
        int from = table.Watcher.Applied.Count;
        await table.CastAsync("skill.whirlwind");
        CastEventDelta whirlwind = Assert.Single(table.Seen(from).SelectMany(snapshot => snapshot.CastEvents ?? []));

        WireLoopbackClient late = await table.Server.ConnectAndJoinAsync("cast-late", awaitPrefetchBeforeTicking: true);
        await using (late)
        {
            JoinAcceptedMessage joined = Assert.Single(
                late.Frames.Select(frame => frame.Decoded.Message).OfType<JoinAcceptedMessage>());

            CastEventDelta running = Assert.Single(joined.RunningCasts ?? []);
            Assert.Equal(
                (whirlwind.SkillKey, whirlwind.ActorId, whirlwind.StartTick),
                (running.SkillKey, running.ActorId, running.StartTick));
            StrengthenDelta strengthening = Assert.Single(joined.Strengthenings ?? []);
            Assert.Equal((whirlwind.ActorId, 25), (strengthening.ActorId, strengthening.Percent));
        }
    }

    [Fact]
    public async Task A_Client_Of_Version_23_Is_Refused()
    {
        await using Table table = await Table.StartAsync();
        Task<ServerConnection> accept = table.Server.Service.AcceptOnThreadPoolAsync();
        using TcpClient old = new();
        await old.ConnectAsync(IPAddress.Loopback, table.Server.Port);
        await accept.WaitAsync(WireLoopbackServer.Timeout);

        ClientHelloMessage hello = new("v23-client");
        NetworkStream stream = old.GetStream();
        await stream.WriteAsync(new LengthPrefixedMessageFramer().Frame(JsonSerializer.SerializeToUtf8Bytes(
            new { protocolVersion = 23, messageKind = hello.MessageKind, sequence = 1UL, payload = hello },
            ProtocolWireOptions.V3)));

        // One rejection, then the server closes.
        using MemoryStream received = new();
        using CancellationTokenSource timeout = new(WireLoopbackServer.Timeout);
        byte[] buffer = new byte[4096];
        try
        {
            for (int read; (read = await stream.ReadAsync(buffer, timeout.Token)) > 0;)
            {
                received.Write(buffer, 0, read);
            }
        }
        catch (IOException)
        {
            // A reset is also a close.
        }

        Assert.True(new LengthPrefixedMessageFramer().TryDeframe(received.ToArray(), out byte[]? payload, out _));
        DecodedProtocolMessage answer = new TransportJsonCodec().Decode(payload!);
        Assert.Equal(
            "Client uses protocol v23; this server uses v24.", Assert.IsType<JoinRejectedMessage>(answer.Message).Reason);
    }

    // A server with a caster and a watcher, and no enemies but the ones a test stands there.
    private sealed class Table : IAsyncDisposable
    {
        private readonly MigrationTestDatabase _db = new();
        private int _nextWolf = 9600;

        public WireLoopbackServer Server { get; private set; } = null!;

        public HeadlessPlayScene Caster { get; private set; } = null!;

        public HeadlessPlayScene Watcher { get; private set; } = null!;

        public Vector3 Feet => Start - new Vector3(0f, 0.5f, 0f);

        public static async Task<Table> StartAsync()
        {
            Table table = new();
            table.Server = await M4AKit.StartAsync(table._db);
            table.Caster = await M4AKit.JoinAsync(table.Server, "cast-caster");
            table.Watcher = await M4AKit.JoinAsync(table.Server, "cast-watcher");
            return table;
        }

        // The caster at the start with nothing spent and nothing running, the watcher well aside, and no wolves.
        public async Task ResetAsync()
        {
            Server.Runtime.Enemies.Clear();
            Place(Watcher, Start + new Vector3(3f, 0f, 10f));
            Place(Caster, Start);
            await StepAsync(10);
            Assert.Null(Server.Runtime.CaptureRunningCasts());
            Place(Caster, Start);
            Assert.True(Server.Runtime.Sessions.TryGet(new PlayerSessionId(Caster.SessionId), out ConnectedPlayer? seat));
            seat!.Cooldowns.Clear();
            PlayerCombatant combatant = M4AKit.Combatant(Server, Caster.SessionId);
            combatant.RestoreMana(combatant.MaxMana);
            await StepAsync(2);
        }

        public int Wolf(float along, float aside)
        {
            int id = _nextWolf++;
            Vector3 eye = M4AKit.Target(Server, Caster.SessionId).EyePosition;
            Vector3 position = eye + (Ahead * along) + new Vector3(0f, -WolfDefinition.CombatAnchorHeight, aside);
            EnemyCombatant combatant = new(
                () => position, new SceneEventHub(), actorId: id, maxHealth: 1_000_000, attackDamage: 1, attackIntervalSeconds: 1f);
            Server.Runtime.Enemies.Add(new EnemyActor(
                combatant, position, aggroRange: 0f, attackRange: 0f, moveSpeed: 0f, displayName: "Wolf", level: 1));
            return id;
        }

        // One command of each client, one server tick, and its snapshot applied by both.
        public async Task StepAsync(int ticks, PlayerInteractionMode casterMode = PlayerInteractionMode.Combat)
        {
            for (int i = 0; i < ticks; i++)
            {
                await Caster.SendCommandAsync(PlayerMoveIntent.None, Ahead, attack: false, casterMode);
                await Watcher.SendCommandAsync(PlayerMoveIntent.None, Vector3.UnitZ, attack: false);
                await Server.TickAsync();
                ulong snapshot = Server.Runtime.CurrentServerTick + 1 - (ulong)Server.Service.SnapshotIntervalTicks;
                foreach (HeadlessPlayScene client in new[] { Caster, Watcher })
                {
                    Assert.True(await client.FlushAsync());
                    await client.PumpToSnapshotAsync(snapshot);
                }
            }
        }

        public async Task<ServerActionMessage> ActAsync(IPlayerActionPayload payload)
        {
            ulong sequence = await Caster.SendActionAsync(payload);
            for (int i = 0; i < 8; i++)
            {
                await StepAsync(1);
                if (Caster.Applied.OfType<ServerActionMessage>()
                    .FirstOrDefault(message => message.Result.ActionSequence == sequence
                        && message.Result.SessionId == Caster.SessionId) is { } result)
                {
                    return result;
                }
            }

            throw new Xunit.Sdk.XunitException($"no result for action {sequence}");
        }

        public async Task CastAsync(string key)
        {
            Vector3? point = key is CastRig.Leap or CastRig.Star ? Feet + (Ahead * 3f) : null;
            ServerActionMessage answer = await ActAsync(new SkillUseIntent(key, Ahead, point));
            Assert.True(answer.Result.Accepted, $"{key}: {answer.Result.Rejection?.Reason}");
        }

        // The snapshots the watcher applied from the given message on.
        public IEnumerable<ServerSnapshotEnvelope> Seen(int from) =>
            Watcher.Applied.Skip(from).OfType<ServerSnapshotMessage>().Select(message => message.Snapshot);

        private void Place(HeadlessPlayScene who, Vector3 position)
        {
            M4AKit.Target(Server, who.SessionId).SetWorldPosition(position);
            who.World.Player.SetWorldPosition(position);
        }

        public async ValueTask DisposeAsync()
        {
            await Caster.DisposeAsync();
            await Watcher.DisposeAsync();
            await Server.DisposeAsync();
            _db.Dispose();
        }
    }
}
