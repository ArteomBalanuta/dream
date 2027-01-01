using Dream.Simulation.Content;
using Dream.Simulation.Enemies;
using Dream.Simulation.SkillContracts;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills.Support.Refusals;

// A caster with steady damage and an enemy in reach in front of them, so that what War Cry does shows in the amounts.
internal sealed class WarCry
{
    public const string Key = "skill.war-cry";

    public static readonly Vector3 Stand = new(44.5f, 1.5f, 44.5f);

    private static readonly Vector3 EnemyGround = new(44.5f, 1f, 46f);

    private readonly Arena _arena;
    private readonly EnemyActor _enemy;

    public WarCry(Arena arena)
    {
        _arena = arena;
        Caster = arena.Join("cryer", Stand);
        Caster.SteadyDamage();
        _enemy = arena.Enemy(EnemyGround);
    }

    public Fighter Caster { get; private set; }

    public static SkillDefinition Skill(string id)
    {
        Assert.True(ContentCatalog.Shipped.TryGetSkill(Key, out SkillDefinition skill), $"{id}: the content has no {Key}");
        Assert.True(skill.StrengthenPercent > 0 && skill.StrengthenTicks > 0, $"{id}: the content gives War Cry no strengthening");
        return skill;
    }

    // Ticks from the start of the cast to the shout's strike.
    public static int StrikeTick(SkillDefinition skill) => Math.Max(0, skill.Timing.TickOf(SkillMarkKind.Strike));

    // The tick by which a cry begun at start must be over, with a quarter of a second to spare. 16 ticks: our own reading.
    public static ulong OverAt(SkillDefinition skill, ulong start) => start + (ulong)(StrikeTick(skill) + skill.StrengthenTicks + 16);

    public ulong Cry()
    {
        Caster.Refresh();
        return Caster.MustCast(Key, Vector3.UnitZ);
    }

    public void StepTo(ulong tick)
    {
        while (_arena.Tick < tick)
        {
            _arena.Step();
        }
    }

    // Past the strike and the lock, where hits and casts count again. 4 ticks to spare: our own reading.
    public void StepPastStrike(SkillDefinition skill, ulong start) =>
        StepTo(start + (ulong)(Math.Max(StrikeTick(skill), skill.Timing.LockTicks) + 4));

    public int Bolt()
    {
        Caster.Refresh();
        int before = _arena.HitsOn(_enemy).Count();
        Caster.MustCast("skill.bolt", Vector3.UnitZ);
        return New(before, "Bolt");
    }

    public int Attack()
    {
        int before = _arena.HitsOn(_enemy).Count();
        Caster.Attack = true;
        for (int i = 0; i < 300 && _arena.HitsOn(_enemy).Count() == before; i++)
        {
            _arena.Step();
        }

        Caster.Attack = false;
        _arena.Step();
        return New(before, "an attack");
    }

    // The same name joins again after its connection was closed.
    public void Reconnect()
    {
        Caster.Leave();
        _arena.Step(8);
        Caster = _arena.Join("cryer", Stand);
        Caster.SteadyDamage();
    }

    private int New(int before, string what)
    {
        Hit[] hits = [.. _arena.HitsOn(_enemy).Skip(before)];
        Assert.True(hits.Length > 0, $"{_arena.Late.Id}: {what} did not hit the enemy in front of the caster");
        return hits[0].Amount;
    }
}
