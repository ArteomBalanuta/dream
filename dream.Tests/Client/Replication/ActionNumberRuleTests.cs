using OpenTK.Mathematics;
using Xunit;
using Dream.Client.Input;
using Dream.Client.Replication;
using Dream.Multiplayer.Protocol;
using Dream.Simulation.Combat;
using Dream.Simulation.Content;
using Dream.Simulation.Enemies;
using Dream.Simulation.Runtime;
using Dream.Simulation.World;

namespace Dream.Tests.Client.Replication;

// Which number the local player's own action result puts in the world.
public class ActionNumberRuleTests
{
    private const string Local = "me";

    private static ActionNumber Resolve(IActionResultPayload? payload, bool accepted = true, string session = Local) =>
        ActionNumberRule.Resolve(
            new AuthoritativeActionResult(session, 1, 1, accepted, payload), Local, ContentCatalog.Shipped);

    private static CombatResolutionResult Swing(int? target = null, CreatureKind? kind = null) =>
        new(target, kind, target is null ? 0 : 5, false, target is null ? 0 : 5, target is null ? 0 : 10);

    [Fact]
    public void AHealingSkillThatRestoredHealth_IsAHealOfThatAmount()
    {
        Assert.Equal(new ActionNumber(ActionNumberKind.Heal, 10), Resolve(new AbilityUsedResult("skill.mend", 0, 0, 10)));
    }

    [Fact]
    public void ASwingThatHitNothing_IsAMiss()
    {
        Assert.Equal(new ActionNumber(ActionNumberKind.Miss, 0), Resolve(Swing()));
    }

    [Fact]
    public void ABoltThatHitNobody_IsAMiss()
    {
        Assert.Equal(new ActionNumber(ActionNumberKind.Miss, 0), Resolve(new AbilityUsedResult("skill.bolt", 0, 0, 0)));
    }

    [Theory]
    [InlineData("skill.mend", 0, 0)]     // a heal of nothing
    [InlineData("skill.mend", 0, -3)]
    [InlineData("skill.bolt", 1, 0)]     // the bolt hit
    [InlineData("skill.cleave", 0, 0)]   // the swing lands later, so the result always says 0
    [InlineData("skill.unknown", 0, 10)]
    public void AnAbilityResultWithNothingToShow_IsNone(string key, int targetsHit, int healed)
    {
        Assert.Equal(ActionNumberKind.None, Resolve(new AbilityUsedResult(key, targetsHit, 0, healed)).Kind);
    }

    [Theory]
    [InlineData(7, CreatureKind.Enemy)]
    [InlineData(8, CreatureKind.Object)]   // a cube
    [InlineData(9, CreatureKind.Player)]
    public void ASwingThatHitSomething_IsNone(int target, CreatureKind kind)
    {
        Assert.Equal(ActionNumberKind.None, Resolve(Swing(target, kind)).Kind);
    }

    [Fact]
    public void ARejectedOrForeignResult_IsNone()
    {
        AbilityUsedResult heal = new("skill.mend", 0, 0, 10);

        Assert.Equal(ActionNumberKind.None, Resolve(heal, accepted: false).Kind);
        Assert.Equal(ActionNumberKind.None, Resolve(Swing(), accepted: false).Kind);
        Assert.Equal(ActionNumberKind.None, Resolve(heal, session: "someone-else").Kind);
        Assert.Equal(ActionNumberKind.None, Resolve(Swing(), session: "ME").Kind);
        Assert.Equal(ActionNumberKind.None, Resolve(null).Kind);
    }

    private static EnemyRegistry Registry(params int[] ids)
    {
        EnemyRegistry registry = new();
        RemoteEnemyStateApplier.ApplyActorSnapshots(registry, ids
            .Select(id => new ActorSnapshot(id, CreatureKind.Enemy, null, new Vector3(6f, 1.5f, id - 3000f), -Vector3.UnitZ, 70, 100, true))
            .ToArray());
        return registry;
    }

    private static EnemyActor Enemy(EnemyRegistry registry, int id)
    {
        Assert.True(registry.TryGetEnemyByActorId(id, out EnemyActor? actor));
        return actor!;
    }

    [Fact]
    public void AMissGoesToTheLiveTargetedEnemy_ElseTheHoveredOne()
    {
        EnemyRegistry registry = Registry(3001, 3002);
        EnemyActor targeted = Enemy(registry, 3001);
        EnemyActor hovered = Enemy(registry, 3002);
        EnemyClickTarget goal = new(targeted, registry);

        Assert.Same(targeted, ActionNumberRule.MissTarget(goal, hovered));
        Assert.Same(targeted, ActionNumberRule.MissTarget(goal, null));
        Assert.Same(hovered, ActionNumberRule.MissTarget(null, hovered));
        Assert.Null(ActionNumberRule.MissTarget(null, null));
    }

    [Fact]
    public void ARemovedTarget_FallsBackToTheHoveredEnemy_ElseNothing()
    {
        EnemyRegistry registry = Registry(3001, 3002);
        EnemyClickTarget goal = new(Enemy(registry, 3001), registry);
        EnemyActor hovered = Enemy(registry, 3002);

        registry.Remove(3001);

        Assert.Same(hovered, ActionNumberRule.MissTarget(goal, hovered));
        Assert.Null(ActionNumberRule.MissTarget(goal, null));
    }
}
