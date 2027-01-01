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
