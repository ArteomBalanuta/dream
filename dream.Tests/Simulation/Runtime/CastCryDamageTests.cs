using OpenTK.Mathematics;
using Xunit;
using Dream.Multiplayer.Protocol;
using Dream.Multiplayer.Sessions;
using Dream.Simulation.Enemies;
using Dream.Simulation.Runtime;

namespace Dream.Tests.Simulation.Runtime;

// War Cry and damage together: a real shout raises the hits that follow it. Each case is played twice, once
// with the caster shouting and once with the other player, so both runs roll alike and differ only in that.
public sealed class CastCryDamageTests
{
    private const string Cry = "skill.war-cry";
    private static readonly PlayerSessionId A = new("cry-damage-a");
    private static readonly PlayerSessionId B = new("cry-damage-b");

    private static void Shout(StrikeRig rig, bool caster, ulong sequence = 1)
    {
        AuthoritativeActionResult result = Assert.Single(rig.Rig.Send(
            rig.Rig.Request(caster ? rig.Caster : rig.Other, sequence, Cry)));
        Assert.True(result.Accepted, result.Rejection?.Reason);
    }

    private static void Act(StrikeRig rig, PlayerActionMessage action)
    {
        AuthoritativeActionResult result = Assert.Single(rig.Rig.Send(action));
        Assert.True(result.Accepted, result.Rejection?.Reason);
    }

    // Ticks until the wolf loses health; the tick it did and how much it lost.
    private static (ulong Tick, int Damage) NextHit(StrikeRig rig, EnemyActor wolf)
    {
        int before = wolf.Combatant.Health.CurrentHealth;
        for (int i = 0; i < 80 && wolf.Combatant.Health.CurrentHealth == before; i++)
        {
            rig.Rig.Tick([]);
        }

        Assert.True(wolf.Combatant.Health.CurrentHealth < before, "nothing hit the wolf");
        return (rig.Rig.Now, before - wolf.Combatant.Health.CurrentHealth);
    }

    // The shouter's own lock lasts up to and including age 14, so age 15 is the first use of their own.
    [Theory]
    [InlineData("attack", false)]
    [InlineData("attack", true)]
    [InlineData("skill.bolt", false)]
    [InlineData("skill.bolt", true)]
    [InlineData("skill.whirlwind", false)]
    [InlineData("skill.whirlwind", true)]
    public void A_Shout_Raises_What_Follows_It(string kind, bool secondary)
    {
        (ulong Tick, int Damage) Run(bool shouts)
        {
            using StrikeRig rig = new(A, B, secondary);
            EnemyActor wolf = rig.Enemy(1.2f);
            Shout(rig, shouts);
            rig.Rig.Tick(14);
            // An attack goes where the body faces, not where the request aims.
            rig.Rig.Body(rig.Caster).SetFacing(-Vector3.UnitX);
            Act(rig, kind == "attack"
                ? new PlayerActionMessage(rig.Caster, 21, new CombatUseIntent(rig.Eye, -Vector3.UnitX))
                : rig.Rig.Request(rig.Caster, 21, kind));

            // A bare attack may land in the tick that takes it.
            int taken = 1_000_000 - wolf.Combatant.Health.CurrentHealth;
            return taken > 0 ? (rig.Rig.Now, taken) : NextHit(rig, wolf);
        }

        (ulong tick, int plain) = Run(shouts: false);
        Assert.True(plain * 125 / 100 > plain, $"a hit of {plain} is too small to show a quarter more");

        Assert.Equal((tick, plain * 125 / 100), Run(shouts: true));
    }

    // A Ground Slam let go before the shout: shouted at its age 21, the strike falls at its age 35, where the
    // front first reaches a target 5.3 m ahead.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_Older_Wave_Gains_From_The_Strike_On(bool secondary)
    {
        (int Age, int Damage) Run(bool shouts)
        {
            using StrikeRig rig = new(A, B, secondary);
            EnemyActor wolf = rig.Enemy(5.3f);
            rig.Cast("skill.ground-slam");
            rig.Rig.Tick(20);
            Shout(rig, shouts, sequence: 20);
            Assert.Equal(21UL, rig.Rig.Now - rig.Start);
            (ulong tick, int damage) = NextHit(rig, wolf);
            return ((int)(tick - rig.Start), damage);
        }

        (int age, int plain) = Run(shouts: false);
        Assert.Equal(35, age);

        Assert.Equal((35, plain * 125 / 100), Run(shouts: true));
    }

    // The shout of the first tick holds from age 14 to 653 of the run, and 654 is no longer raised. A wave
    // reaches 4 m at its age 30.
    [Theory]
    [InlineData(623, true)]
    [InlineData(624, false)]
    public void Each_Hit_Is_Judged_When_It_Falls(int castAt, bool raised)
    {
        (ulong Tick, int Damage) Run(bool shouts)
        {
            using StrikeRig rig = new(A, B);
            EnemyActor wolf = rig.Enemy(4f);
            ulong shout = rig.Rig.Now + 1;
            Shout(rig, shouts);
            while (rig.Rig.Now + 1 < shout + (ulong)castAt)
            {
                rig.Rig.Tick(1);
            }

            rig.Cast("skill.ground-slam");
            (ulong tick, int damage) = NextHit(rig, wolf);
            return (tick - shout, damage);
        }

        (ulong tick, int plain) = Run(shouts: false);
        Assert.Equal((ulong)(castAt + 30), tick);

        Assert.Equal((tick, raised ? plain * 125 / 100 : plain), Run(shouts: true));
    }
}
