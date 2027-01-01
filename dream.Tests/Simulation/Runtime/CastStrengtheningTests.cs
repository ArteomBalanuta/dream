using OpenTK.Mathematics;
using Xunit;
using Dream.Multiplayer.Protocol;
using Dream.Multiplayer.Sessions;
using Dream.Simulation.Combat;
using Dream.Simulation.Content;
using Dream.Simulation.Enemies;
using Dream.Simulation.Players;
using Dream.Simulation.Runtime;
using Dream.Simulation.SkillContracts;
using Dream.Simulation.World;

namespace Dream.Tests.Simulation.Runtime;

// War Cry's strengthening: when it begins, what the clients are told, and what ends it.
public sealed class CastStrengtheningTests
{
    private const string Cry = "skill.war-cry";
    private static readonly PlayerSessionId A = new("cry-a");
    private static readonly PlayerSessionId B = new("cry-b");

    private static (ulong Start, ulong End, int Percent) Fields(CastRig rig, PlayerSessionId session)
    {
        ConnectedPlayer seat = rig.Seat(session);
        return (seat.StrengthenStartTick, seat.StrengthenEndTick, seat.StrengthenPercent);
    }

    // The ticks one by one, with the deltas each of their snapshots carries.
    private static List<(ulong Tick, StrengthenDelta Delta)> Run(CastRig rig, int ticks)
    {
        List<(ulong, StrengthenDelta)> sent = [];
        for (int i = 0; i < ticks; i++)
        {
            rig.Tick(1);
            foreach (StrengthenDelta delta in rig.Runtime.ExportServerSnapshotEnvelope().Strengthenings ?? [])
            {
                sent.Add((rig.Now, delta));
            }
        }

        return sent;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_Shout_Strengthens_From_Its_Strike(bool secondary)
    {
        using CastRig rig = new(A, B);
        PlayerSessionId caster = secondary ? B : A;
        Assert.True(Assert.Single(rig.Send(rig.Request(caster, 1, Cry))).Accepted);
        ulong start = rig.Now;

        Assert.Empty(Run(rig, 13));
        Assert.Equal((0UL, 0UL, 0), Fields(rig, caster));

        (ulong tick, StrengthenDelta delta) = Assert.Single(Run(rig, 1));
        Assert.Equal(start + 14, tick);
        Assert.Equal(new StrengthenDelta(rig.Target(caster).ActorId, start + 14, start + 654, 25), delta);
        Assert.Equal((start + 14, start + 654, 25), Fields(rig, caster));

        // Nothing more is said, also not at its normal end.
        Assert.Empty(Run(rig, 660));
        Assert.Null(rig.Runtime.CaptureStrengthenings());
    }

    [Fact]
    public void A_Second_Shout_Renews()
    {
        using CastRig rig = new(A, B);
        Assert.True(ContentCatalog.Shipped.TryGetSkill(Cry, out SkillDefinition? shipped));
        // Without its cooldown, which outlasts the strengthening.
        SkillDefinition again = shipped! with { CooldownTicks = 0 };
        void Shout(ulong sequence)
        {
            AuthoritativeActionResult result = rig.Runtime.StartCast(
                rig.Request(A, sequence, Cry), again, rig.Seat(A), rig.Seat(A).LastAcceptedCommandSequence ?? 0);
            Assert.True(result.Accepted, result.Rejection?.Reason);
        }

        Shout(1);
        ulong first = rig.Now;
        Assert.Equal(first + 14, Assert.Single(Run(rig, 100)).Delta.StartTick);

        Shout(2);
        ulong second = rig.Now;
        (ulong tick, StrengthenDelta delta) = Assert.Single(Run(rig, 100));

        Assert.Equal(second + 14, tick);
        Assert.Equal(new StrengthenDelta(rig.Target(A).ActorId, second + 14, second + 654, 25), delta);
        Assert.Equal((second + 14, second + 654, 25), Fields(rig, A));
    }

    // A shout that has struck, and a cast that is over.
    private static CastRig Shouted(bool secondary, out PlayerSessionId caster, out StrengthenDelta begun)
    {
        CastRig rig = new(A, B);
        caster = secondary ? B : A;
        Assert.True(Assert.Single(rig.Send(rig.Request(caster, 1, Cry))).Accepted);
        begun = Assert.Single(Run(rig, 70)).Delta;
        Assert.Null(rig.Runtime.CaptureRunningCasts());
        return rig;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Death_Ends_It_Also_Without_A_Cast(bool secondary)
    {
        using CastRig rig = Shouted(secondary, out PlayerSessionId caster, out StrengthenDelta begun);

        WaveIRuntimeKit.Kill(rig.Runtime, caster.Value);
        (ulong tick, StrengthenDelta delta) = Assert.Single(Run(rig, 5));

        Assert.Equal(begun with { EndTick = tick }, delta);
        Assert.Equal((0UL, 0UL, 0), Fields(rig, caster));
        Assert.Null(rig.Runtime.CaptureStrengthenings());
    }

    // Killed by another player's attack in the tick of the strike, after the shout has been looked at.
    [Fact]
    public void A_Shouter_Killed_After_The_Strike_Loses_It_At_Once()
    {
        using StrikeRig rig = new(A, B);
        CastRig cast = rig.Rig;
        cast.Runtime.PvpEnabled = true;
        WaveIRuntimeKit.EndProtection(cast.Runtime, B);
        IAuthoritativePlayerTarget shouter = cast.Target(A);
        IAuthoritativePlayerTarget killer = cast.Target(B);
        Vector3 facing = new(killer.Facing.X, 0f, killer.Facing.Z);
        facing.Normalize();
        shouter.SetWorldPosition(killer.Position + (facing * 1.2f));
        cast.Tick(10);
        shouter.Combatant.Health.SetAuthoritativeState(1, shouter.Combatant.Health.MaxHealth);
        rig.Cast(Cry);
        rig.Until(13);
        cast.Runtime.ExportServerSnapshotEnvelope();

        cast.Send(new PlayerActionMessage(
            B, 1, new CombatUseIntent(killer.EyePosition, killer.Facing)));

        Assert.False(shouter.IsAlive);
        ulong struck = rig.Start + 14;
        Assert.Equal(struck, cast.Now);
        Assert.Equal(
            [
                new StrengthenDelta(shouter.ActorId, struck, struck + 640, 25),
                new StrengthenDelta(shouter.ActorId, struck, struck, 25)
            ],
            cast.Runtime.ExportServerSnapshotEnvelope().Strengthenings!);
        Assert.Equal((0UL, 0UL, 0), Fields(cast, A));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void It_Outlasts_Combat_Mode(bool secondary)
    {
        using CastRig rig = Shouted(secondary, out PlayerSessionId caster, out StrengthenDelta begun);

        rig.Tick([CastRig.Command(caster, 50) with
        {
            RequestedMode = new PlayerModeSwitchIntent(PlayerInteractionMode.Building)
        }]);

        Assert.Empty(Run(rig, 5));
        Assert.Equal((begun.StartTick, begun.EndTick, 25), Fields(rig, caster));
    }

    // A disconnect says nothing; neither the next player on the seat nor the same one again is strengthened.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_Seat_That_Comes_Back_Has_None(bool secondary)
    {
        using CastRig rig = Shouted(secondary, out PlayerSessionId caster, out _);
        rig.Runtime.ExportServerSnapshotEnvelope();

        rig.Runtime.DetachRemoteSession(caster);
        Assert.Empty(Run(rig, 2));
        JoinAcceptedMessage next = rig.Host.JoinSession("cry-c", "Carol");
        JoinAcceptedMessage again = rig.Host.JoinSession(caster.Value, "Again");

        Assert.Null(next.Strengthenings);
        Assert.Null(again.Strengthenings);
        Assert.Equal((0UL, 0UL, 0), Fields(rig, new PlayerSessionId("cry-c")));
        Assert.Equal((0UL, 0UL, 0), Fields(rig, caster));
        Assert.Empty(Run(rig, 2));
    }

    // The shout strikes and its player leaves before the next snapshot has told anybody.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_Shout_Not_Yet_Told_Leaves_With_Its_Player(bool secondary)
    {
        using CastRig rig = new(A, B);
        PlayerSessionId caster = secondary ? B : A;
        Assert.True(Assert.Single(rig.Send(rig.Request(caster, 1, Cry))).Accepted);
        rig.Tick(13);
        rig.Runtime.ExportServerSnapshotEnvelope();
        rig.Tick(1);
        Assert.NotEqual(0UL, rig.Seat(caster).StrengthenEndTick);
        var actorId = rig.Target(caster).ActorId;

        rig.Runtime.DetachRemoteSession(caster);
        rig.Host.JoinSession("cry-c", "Carol");
        Assert.Equal(actorId, rig.Target(new PlayerSessionId("cry-c")).ActorId);
        rig.Tick(1);

        Assert.Null(rig.Runtime.ExportServerSnapshotEnvelope().Strengthenings);
    }

    // Killed by an enemy in the very tick of the strike, before the strike is looked at.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_Dead_Do_Not_Shout(bool secondary)
    {
        using StrikeRig rig = new(A, B, secondary);
        SceneEventHub events = new();
        Vector3 place = rig.Place(30f) - new Vector3(0f, WolfDefinition.CombatAnchorHeight, 0f);
        EnemyCombatant combatant = new(() => place, events, actorId: 9900, maxHealth: 1_000_000, attackDamage: 100_000, attackIntervalSeconds: 1f);
        EnemyActor wolf = new(combatant, place, aggroRange: 5f, attackRange: 3f, moveSpeed: 0f, displayName: "Wolf", level: 1);
        rig.Rig.Runtime.Enemies.Add(wolf);
        rig.Cast(Cry);
        rig.Until(13);
        IAuthoritativePlayerTarget caster = rig.Rig.Target(rig.Caster);
        Assert.True(caster.IsAlive);
        rig.Rig.Runtime.ExportServerSnapshotEnvelope();

        wolf.SetPosition(caster.Position + new Vector3(-1.5f, 0f, 0f));
        rig.Until(14);

        Assert.False(caster.IsAlive);
        ServerSnapshotEnvelope snapshot = rig.Rig.Runtime.ExportServerSnapshotEnvelope();
        Assert.Null(snapshot.Strengthenings);
        CastEndDelta end = Assert.Single(snapshot.CastEnds!);
        Assert.Equal((caster.ActorId, rig.Start, CastEndReason.Died), (end.ActorId, end.StartTick, end.Reason));
        Assert.Equal((0UL, 0UL, 0), Fields(rig.Rig, rig.Caster));
    }
}
