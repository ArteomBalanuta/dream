using OpenTK.Mathematics;
using Xunit;
using Dream.Multiplayer.Protocol;
using Dream.Multiplayer.Sessions;
using Dream.Simulation.Runtime;
using Dream.Simulation.World;

namespace Dream.Tests.Simulation.Runtime;

// What a running strengthening does to damage. The rolls are seeded by tick, session, action and target, so
// two rigs set up alike differ only in the strengthening.
public sealed class CastDamagePercentTests
{
    private const string Attack = "attack";
    private const string Cleave = "skill.cleave";
    private const string Bolt = "skill.bolt";
    private const string Mend = "skill.mend";

    // Inside the reach of a bare attack.
    private const float Near = 1.2f;
    private static readonly PlayerSessionId A = new("percent-a");
    private static readonly PlayerSessionId B = new("percent-b");

    private static void Strengthen(StrikeRig rig, PlayerSessionId session, ulong start, ulong end)
    {
        ConnectedPlayer seat = rig.Rig.Seat(session);
        seat.StrengthenStartTick = start;
        seat.StrengthenEndTick = end;
        seat.StrengthenPercent = 25;
    }

    private static PlayerActionMessage Use(StrikeRig rig, string kind)
        => kind == Attack
            ? new PlayerActionMessage(rig.Caster, 11, new CombatUseIntent(rig.Eye, -Vector3.UnitX))
            : rig.Rig.Request(rig.Caster, 11, kind);

    // An attack goes where the body faces, not where the request aims.
    private static void FaceTheWay(StrikeRig rig) => rig.Rig.Body(rig.Caster).SetFacing(-Vector3.UnitX);

    // One use against one enemy or the other player; the tick of its first hit and what that hit took.
    private static (ulong Tick, int Damage) FirstHit(string kind, bool player, bool secondary, (ulong Start, ulong End)? window)
    {
        using StrikeRig rig = new(A, B, secondary);
        Func<int> health;
        if (player)
        {
            rig.Rig.Runtime.PvpEnabled = true;
            WaveIRuntimeKit.EndProtection(rig.Rig.Runtime, A);
            WaveIRuntimeKit.EndProtection(rig.Rig.Runtime, B);
            IAuthoritativePlayerTarget victim = rig.Rig.Target(rig.Other);
            victim.SetWorldPosition(rig.Feet + new Vector3(-Near, 0f, 0f));
            // Armour comes off after the percent and rounds again, so the victim has none.
            victim.Combatant.BaseStats.Agility = 0;
            victim.Combatant.ApplyBaseStats(victim.Combatant.BaseStats);
            Assert.Equal(0, victim.Combatant.MitigationArmor);
            health = victim.CurrentHealth;
        }
        else
        {
            var enemy = rig.Enemy(Near);
            health = () => enemy.Combatant.Health.CurrentHealth;
        }

        if (window is { } running)
        {
            Strengthen(rig, rig.Caster, running.Start, running.End);
        }

        FaceTheWay(rig);
        int before = health();
        AuthoritativeActionResult result = Assert.Single(rig.Rig.Send(Use(rig, kind)));
        Assert.True(result.Accepted, result.Rejection?.Reason);
        for (int i = 0; i < 40 && health() == before; i++)
        {
            rig.Rig.Tick([]);
        }

        Assert.True(health() < before, $"{kind} hit nothing");
        return (rig.Rig.Now, before - health());
    }

    [Theory]
    [InlineData(Attack, false, false)]
    [InlineData(Attack, true, false)]
    [InlineData(Bolt, false, true)]
    [InlineData(Bolt, true, false)]
    [InlineData(Cleave, false, false)]
    [InlineData(Cleave, true, true)]
    [InlineData(CastRig.Dash, false, true)]
    [InlineData(CastRig.Dash, true, false)]
    public void Every_Hit_Is_Raised_Inside_The_Window_Only(string kind, bool player, bool secondary)
    {
        (ulong tick, int plain) = FirstHit(kind, player, secondary, window: null);
        int raised = plain * 125 / 100;
        Assert.True(raised > plain, $"a hit of {plain} is too small to show a quarter more");

        // From the start tick on, and no longer on the end tick; judged at the hit, not at the use.
        Assert.Equal((tick, raised), FirstHit(kind, player, secondary, (tick, tick + 30)));
        Assert.Equal((tick, raised), FirstHit(kind, player, secondary, (tick - 5, tick + 1)));
        Assert.Equal((tick, plain), FirstHit(kind, player, secondary, (tick - 5, tick)));
        Assert.Equal((tick, plain), FirstHit(kind, player, secondary, (tick + 1, tick + 30)));
    }

    private static CombatResolutionResult Strike(StrikeRig rig, Vector3 direction)
    {
        FaceTheWay(rig);
        AuthoritativeActionResult result = Assert.Single(rig.Rig.Send(
            new PlayerActionMessage(rig.Caster, 11, new CombatUseIntent(rig.Eye, direction))));
        Assert.True(result.Accepted, result.Rejection?.Reason);
        return Assert.IsType<CombatResolutionResult>(result.Payload);
    }

    // Damage to a block, what Mend restores, and an attack on an enemy while only the given seat is strengthened.
    private static (int Block, int Healed, int Enemy) Outcomes(bool? strengthenCaster)
    {
        int block;
        using (StrikeRig rig = Begin(strengthenCaster))
        {
            Cube? cube = rig.Rig.Runtime.Map.TryAddCube(
                new Vector3(rig.Place(Near).X, rig.Eye.Y, rig.Eye.Z), isStatic: true, withPhysics: false);
            Assert.NotNull(cube);
            block = Strike(rig, -Vector3.UnitX).DamageApplied;
        }

        int healed;
        using (StrikeRig rig = Begin(strengthenCaster))
        {
            IAuthoritativePlayerTarget caster = rig.Rig.Target(rig.Caster);
            caster.Combatant.ApplyDamage(60);
            int hurt = caster.CurrentHealth();
            Assert.True(Assert.Single(rig.Rig.Send(Use(rig, Mend))).Accepted);
            healed = caster.CurrentHealth() - hurt;
        }

        using StrikeRig last = Begin(strengthenCaster);
        last.Enemy(Near);
        return (block, healed, Strike(last, -Vector3.UnitX).DamageApplied);

        static StrikeRig Begin(bool? strengthenCaster)
        {
            StrikeRig rig = new(A, B);
            if (strengthenCaster is bool caster)
            {
                Strengthen(rig, caster ? rig.Caster : rig.Other, rig.Start, rig.Start + 100);
            }

            return rig;
        }
    }

    [Fact]
    public void Healing_Blocks_And_Others_Stay()
    {
        (int block, int healed, int enemy) = Outcomes(strengthenCaster: null);
        Assert.True(block > 0 && healed > 0 && enemy > 0);

        // Another player's strengthening raises nothing of the caster's.
        Assert.Equal((block, healed, enemy), Outcomes(strengthenCaster: false));
        // The caster's own raises the hit on the enemy, and still neither the block nor the healing.
        Assert.Equal((block, healed, enemy * 125 / 100), Outcomes(strengthenCaster: true));
    }
}
