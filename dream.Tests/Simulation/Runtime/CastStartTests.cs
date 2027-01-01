using OpenTK.Mathematics;
using Xunit;
using Dream.Multiplayer.Protocol;
using Dream.Multiplayer.Sessions;
using Dream.Simulation.Enemies;
using Dream.Simulation.Inventory;
using Dream.Simulation.Players;
using Dream.Simulation.Runtime;
using Dream.Simulation.SkillContracts;
using Dream.Simulation.World;

namespace Dream.Tests.Simulation.Runtime;

// A host with two seats in Combat mode, driven by commands and queued requests like the dedicated server.
internal sealed class CastRig : IDisposable
{
    public const string Dash = "skill.dash-strike";
    public const string Leap = "skill.leap-slam";
    public const string Star = "skill.falling-star";

    private ulong _receiveOrder;

    // The first to join holds the runtime's primary seat.
    public CastRig(PlayerSessionId first, PlayerSessionId second)
    {
        Runtime = new WorldSessionRuntime(WorldDefaults.StartupFloorSize, WaveIRuntimeKit.FarStart, new SceneEventHub());
        Host = new RuntimeAuthoritativeSessionHost(Runtime);
        Host.JoinSession(first.Value, "Alice");
        Host.JoinSession(second.Value, "Bob");
        Tick(10);
        Tick([Command(first, 1, combat: true), Command(second, 1, combat: true)]);
        Runtime.ExportServerSnapshotEnvelope();
    }

    public WorldSessionRuntime Runtime { get; }

    public RuntimeAuthoritativeSessionHost Host { get; }

    public ulong Now { get; private set; }

    public static PlayerCommandFrame Command(
        PlayerSessionId session, ulong sequence, bool combat = false, PlayerMoveIntent? move = null, bool use = false)
        => new(
            session,
            sequence,
            new PlayerModeSwitchIntent(combat ? PlayerInteractionMode.Combat : null),
            move ?? PlayerMoveIntent.None,
            PlayerLookIntent.None,
            PrimaryUsePressed: use);

    public PlayerActionMessage Request(
        PlayerSessionId session, ulong sequence, string key = Dash, ulong? startCommand = null)
    {
        Vector3 feet = Body(session).GetWorldPosition() - new Vector3(0f, 0.5f, 0f);
        Vector3 west = new(-1f, 0f, 0f);
        return new PlayerActionMessage(
            session,
            sequence,
            new SkillUseIntent(key, west, key is Leap or Star ? feet + (west * 3f) : null, startCommand));
    }

    public IReadOnlyList<AuthoritativeActionResult> Tick(
        PlayerCommandFrame[] commands, params PlayerActionMessage[] actions)
        => Host.AdvanceTick(
            ++Now,
            SimulationClock.FixedDeltaSeconds,
            commands,
            [.. actions.Select(message => new QueuedPlayerAction(++_receiveOrder, message.SessionId, message))],
            PlayerSimulationTuning.AuthoritativeDefault);

    public IReadOnlyList<AuthoritativeActionResult> Send(params PlayerActionMessage[] actions) => Tick([], actions);

    public void Tick(int count)
    {
        for (int i = 0; i < count; i++)
        {
            Assert.Empty(Tick([]));
        }
    }

    public IAuthoritativePlayerTarget Target(PlayerSessionId session) => WaveIRuntimeKit.Target(Runtime, session.Value);

    public Player Body(PlayerSessionId session)
        => Target(session) is RemoteSessionPlayerState secondary ? secondary.PhysicsPlayer : Runtime.Player;

    public ConnectedPlayer Seat(PlayerSessionId session)
    {
        Assert.True(Runtime.Sessions.TryGet(session, out ConnectedPlayer? player));
        return player!;
    }

    public IReadOnlyList<CastEventDelta> Casts() => Runtime.ExportServerSnapshotEnvelope().CastEvents ?? [];

    public void Dispose() => Host.Dispose();
}

// When a request for one of the eight starts: with its movement command, or on arrival without one.
public sealed class CastStartTests
{
    private const string Stale = "Action sequence is stale or has already been accepted.";
    private static readonly PlayerSessionId A = new("start-a");
    private static readonly PlayerSessionId B = new("start-b");

    private static void Started(CastRig rig, AuthoritativeActionResult result, PlayerSessionId session, ulong sequence)
    {
        Assert.True(result.Accepted, result.Rejection?.Reason);
        Assert.Equal((session.Value, sequence, rig.Now), (result.SessionId, result.ActionSequence, result.ServerTick));
        SkillMotionState motion = rig.Body(session).SkillMotion.State;
        Assert.True(motion.IsActive);
    }

    // The body steps in the very tick of the start, and a dash ends its 5 m where it was aimed.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Starts_With_Its_Command(bool secondary)
    {
        using CastRig rig = new(A, B);
        PlayerSessionId caster = secondary ? B : A;
        PlayerActionMessage request = rig.Request(caster, 1, startCommand: 5);
        Vector3 from = rig.Body(caster).GetWorldPosition();

        AuthoritativeActionResult result = Assert.Single(rig.Tick([CastRig.Command(caster, 5)], request));

        Started(rig, result, caster, 1);
        SkillMotionState motion = rig.Body(caster).SkillMotion.State;
        Assert.Equal((0, 5UL, SkillMotionKind.Dash), (motion.Step, motion.StartSequence, motion.Spec.Kind));
        CastEventDelta cast = Assert.Single(rig.Casts());
        Assert.Equal((CastRig.Dash, rig.Now, rig.Target(caster).ActorId), (cast.SkillKey, cast.StartTick, cast.ActorId));
        Assert.Equal(new Vector3(-1f, 0f, 0f), cast.Direction);
        Assert.Null(cast.Target);

        rig.Tick(21);
        Vector3 moved = rig.Body(caster).GetWorldPosition() - from;
        Assert.Equal(-5f, moved.X, 0.01f);
        Assert.Equal(0f, moved.Z, 0.01f);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Starts_On_Arrival(bool secondary)
    {
        using CastRig rig = new(A, B);
        PlayerSessionId caster = secondary ? B : A;

        AuthoritativeActionResult result = Assert.Single(rig.Send(rig.Request(caster, 1)));

        Started(rig, result, caster, 1);
        Assert.Single(rig.Casts());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_Later_Command_Is_Enough(bool secondary)
    {
        using CastRig rig = new(A, B);
        PlayerSessionId caster = secondary ? B : A;

        Assert.Empty(rig.Send(rig.Request(caster, 1, startCommand: 5)));
        Assert.Empty(rig.Tick([CastRig.Command(caster, 4)]));
        Assert.Empty(rig.Casts());

        AuthoritativeActionResult result = Assert.Single(rig.Tick([CastRig.Command(caster, 7)]));

        Started(rig, result, caster, 1);
        Assert.Equal(7UL, rig.Body(caster).SkillMotion.State.StartSequence);
    }

    public static TheoryData<string, bool, bool> EveryStart()
    {
        TheoryData<string, bool, bool> data = [];
        foreach (string key in new[]
        {
            "skill.whirlwind", "skill.leap-slam", "skill.ground-slam", "skill.dash-strike",
            "skill.multishot", "skill.falling-star", "skill.frost-nova", "skill.war-cry"
        })
        {
            foreach (bool secondary in new[] { false, true })
            {
                data.Add(key, secondary, false);
                data.Add(key, secondary, true);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(EveryStart))]
    public void Each_Of_The_Eight_Starts_With_Its_Command_Or_On_Arrival(string key, bool secondary, bool withCommand)
    {
        using CastRig rig = new(A, B);
        PlayerSessionId caster = secondary ? B : A;
        PlayerActionMessage request = rig.Request(caster, 1, key, startCommand: withCommand ? 5UL : null);
        Vector3? point = ((SkillUseIntent)request.Payload).AimPoint;
        Vector3 eye = rig.Target(caster).EyePosition;

        if (withCommand)
        {
            Assert.Empty(rig.Send(request));
        }

        AuthoritativeActionResult result = Assert.Single(
            withCommand ? rig.Tick([CastRig.Command(caster, 5)]) : rig.Send(request));

        Started(rig, result, caster, 1);
        CastEventDelta cast = Assert.Single(rig.Casts());
        Assert.Equal((key, rig.Now, rig.Target(caster).ActorId), (cast.SkillKey, cast.StartTick, cast.ActorId));
        Assert.Equal(eye.X, cast.Origin.X, 0.001f);
        Assert.Equal(eye.Y, cast.Origin.Y, 0.001f);
        Assert.Equal(eye.Z, cast.Origin.Z, 0.001f);
        Assert.Equal(new Vector3(-1f, 0f, 0f), cast.Direction);
        if (point is Vector3 place)
        {
            Assert.Equal(place.X, cast.Target!.Value.X, 0.001f);
            Assert.Equal(place.Y, cast.Target.Value.Y, 0.001f);
            Assert.Equal(place.Z, cast.Target.Value.Z, 0.001f);
        }
        else
        {
            Assert.Null(cast.Target);
        }
    }

    // Bare-handed and with a bow: both start, and both hit.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_Weapon_Does_Not_Matter(bool bow)
    {
        using StrikeRig rig = new(A, B);
        WorldSessionRuntime runtime = rig.Rig.Runtime;
        if (bow)
        {
            (bool given, string message) = runtime.DevGive(A, "gear.long-bow", null, 1);
            Assert.True(given, message);
            int slot = runtime.TryCaptureInventorySnapshot(A)!.Value.Slots
                .First(candidate => candidate.Item?.ItemKind == "gear.long-bow").SlotIndex;
            AuthoritativeActionResult equipped =
                Assert.Single(rig.Rig.Send(new PlayerActionMessage(A, 1, new InventoryEquipIntent(slot))));
            Assert.True(equipped.Accepted, equipped.Rejection?.Reason);
        }
        else
        {
            // A seat starts with a hammer in hand.
            AuthoritativeActionResult emptied = Assert.Single(rig.Rig.Send(
                new PlayerActionMessage(A, 1, new InventoryUnequipIntent(InventoryConstants.EquippedSlotIndex))));
            Assert.True(emptied.Accepted, emptied.Rejection?.Reason);
        }

        Assert.Equal(
            bow ? "gear.long-bow" : null,
            runtime.TryCaptureInventorySnapshot(A)!.Value.EquippedSlot!.Value.Item?.ItemKind);
        EnemyActor wolf = rig.Enemy(2f);

        rig.Cast("skill.whirlwind");
        rig.Until(10);

        Assert.Equal([(10, StrikeRig.Id(wolf))], rig.Hits);
    }

    [Theory]
    [InlineData(15, false)]
    [InlineData(15, true)]
    [InlineData(16, false)]
    [InlineData(16, true)]
    [InlineData(17, false)]
    [InlineData(17, true)]
    public void Sixteen_Ticks_Are_The_Limit(int late, bool secondary)
    {
        using CastRig rig = new(A, B);
        PlayerSessionId caster = secondary ? B : A;
        int mana = rig.Target(caster).Combatant.CurrentMana;
        Assert.Empty(rig.Send(rig.Request(caster, 1, startCommand: 100)));
        ulong taken = rig.Now;

        List<(ulong Tick, AuthoritativeActionResult Result)> answers = [];
        for (int after = 1; after <= 20; after++)
        {
            PlayerCommandFrame[] commands = after == late ? [CastRig.Command(caster, 100)] : [];
            foreach (AuthoritativeActionResult result in rig.Tick(commands))
            {
                answers.Add((rig.Now, result));
            }
        }

        (ulong tick, AuthoritativeActionResult answer) = Assert.Single(answers);
        Assert.Equal(taken + (ulong)Math.Min(late, 16), tick);
        Assert.Equal(late <= 16, answer.Accepted);
        if (late > 16)
        {
            Assert.Equal("Skill rejected: the cast came too late.", answer.Rejection?.Reason);
            Assert.Equal(mana, rig.Target(caster).Combatant.CurrentMana);
            Assert.True(rig.Seat(caster).Cooldowns.IsReady(CastRig.Dash, rig.Now));
            Assert.Empty(rig.Casts());
        }
    }

    [Fact]
    public void One_Request_Per_Tick()
    {
        using CastRig rig = new(A, B);
        PlayerActionMessage dash = rig.Request(A, 1, startCommand: 5);
        PlayerActionMessage leap = rig.Request(A, 2, CastRig.Leap, startCommand: 5);
        Assert.Empty(rig.Send(dash, leap));

        Started(rig, Assert.Single(rig.Tick([CastRig.Command(A, 5)])), A, 1);

        AuthoritativeActionResult second = Assert.Single(rig.Tick([]));
        Assert.Equal((2UL, "Skill rejected: still casting."), (second.ActionSequence, second.Rejection?.Reason));
        Assert.Empty(rig.Tick([]));
    }

    [Fact]
    public void A_Fifth_Waiting_Request_Is_Refused()
    {
        using CastRig rig = new(A, B);
        int mana = rig.Target(B).Combatant.CurrentMana;
        PlayerActionMessage[] requests =
            [.. Enumerable.Range(1, 5).Select(i => rig.Request(B, (ulong)i, startCommand: 100))];

        AuthoritativeActionResult result = Assert.Single(rig.Send(requests));

        Assert.Equal((5UL, rig.Now), (result.ActionSequence, result.ServerTick));
        Assert.Equal("Skill rejected: still casting.", result.Rejection?.Reason);
        Assert.Equal(mana, rig.Target(B).Combatant.CurrentMana);
        Assert.Empty(rig.Casts());
    }

    [Fact]
    public void Sequences_Stay_In_Order()
    {
        using CastRig rig = new(A, B);
        int mana = rig.Target(A).Combatant.CurrentMana;

        // An action before the request in the same tick stays valid.
        PlayerActionMessage earlier = new(A, 1, new InventoryUnequipIntent(0));
        IReadOnlyList<AuthoritativeActionResult> results = rig.Send(earlier, rig.Request(A, 2));
        Assert.Equal([2UL, 1UL], results.Select(result => result.ActionSequence));
        Assert.True(results[0].Accepted, results[0].Rejection?.Reason);
        Assert.NotEqual(Stale, results[1].Rejection?.Reason);
        Assert.InRange(rig.Target(A).Combatant.CurrentMana, mana - 10, mana - 9);

        // A number already used, and the same number twice in one tick: one answer each.
        AuthoritativeActionResult stale = Assert.Single(rig.Send(rig.Request(A, 2, CastRig.Leap)));
        Assert.Equal(Stale, stale.Rejection?.Reason);
        PlayerActionMessage twice = rig.Request(B, 1, startCommand: 100);
        stale = Assert.Single(rig.Send(twice, rig.Request(B, 1, CastRig.Leap)));
        Assert.Equal(Stale, stale.Rejection?.Reason);
    }

    [Fact]
    public void A_Repeated_Command_Starts_Nothing_Again()
    {
        using CastRig rig = new(A, B);
        Assert.Single(rig.Tick([CastRig.Command(A, 5)], rig.Request(A, 1, startCommand: 5)));
        Assert.Single(rig.Casts());

        for (int i = 0; i < 40; i++)
        {
            Assert.Empty(rig.Tick([CastRig.Command(A, 5)]));
        }

        Assert.Empty(rig.Casts());
    }

    // A command's own attack raises the accepted sequence past the waiting request, which keeps waiting and
    // is answered once, by its start.
    [Fact]
    public void A_Use_That_Overtakes_A_Request_Gives_No_Second_Answer()
    {
        using CastRig rig = new(A, B);

        IReadOnlyList<AuthoritativeActionResult> results =
            rig.Tick([CastRig.Command(A, 10, use: true)], rig.Request(A, 1, startCommand: 12));

        Assert.Equal([10UL], results.Select(result => result.ActionSequence));
        Started(rig, Assert.Single(rig.Tick([CastRig.Command(A, 12)])), A, 1);
    }

    [Fact]
    public void Two_Casters_In_Ordinal_Order()
    {
        // The later name holds the primary seat and sends first.
        using CastRig rig = new(B, A);

        IReadOnlyList<AuthoritativeActionResult> results = rig.Send(rig.Request(B, 1), rig.Request(A, 1));

        Assert.Equal([A.Value, B.Value], results.Select(result => result.SessionId));
        Assert.All(results, result => Assert.True(result.Accepted, result.Rejection?.Reason));
        Assert.Equal(
            [rig.Target(A).ActorId, rig.Target(B).ActorId], rig.Casts().Select(cast => cast.ActorId));
    }

    // A join of a session that is still seated starts its numbers anew, and nothing of the old ones waits.
    [Fact]
    public void A_Seat_That_Joins_Again_Counts_Anew()
    {
        using CastRig rig = new(A, B);
        Assert.Empty(rig.Send(rig.Request(B, 7, startCommand: 100)));

        rig.Host.JoinSession(B.Value, "Bob");

        Assert.Empty(rig.Send(rig.Request(B, 1, CastRig.Leap, startCommand: 100)));
        AuthoritativeActionResult result = Assert.Single(rig.Tick([CastRig.Command(B, 100)]));
        Started(rig, result, B, 1);
        Assert.Equal(SkillMotionKind.Leap, rig.Body(B).SkillMotion.State.Spec.Kind);
        Assert.Empty(rig.Tick([]));
    }
}
