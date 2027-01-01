using Dream.Simulation.Content;
using Dream.Simulation.Enemies;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Order;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

// A server with players over loopback has no scene and loads no figure and no clip: what casts and hits here needs no
// skeleton, old or new. That the new one is absent is not asked, as a later slice brings it.
public sealed class R118_SkillsWorkWithoutTheNewSkeletonTests
{
    [NewSkillsAcceptanceFact("R118")]
    public void EightSkillsCastAndHitOnAServerWithoutFigureAndClip() => Arena.Run("R118", arena =>
    {
        Fighter caster = arena.Join("caster", EightSkills.Caster);
        EnemyActor enemy = arena.Enemy(new Vector3(EightSkills.Caster.X, 1f, EightSkills.Caster.Z + 2f));
        caster.SteadyDamage();
        List<string> failed = [];
        foreach (string key in EightSkills.Keys)
        {
            SkillDefinition row = EightSkills.Row("R118", key);
            caster.Place(EightSkills.Caster);
            caster.Refresh();

            // Ahead and within reach of every skill; beside the landing of the leap, so that it does not stand in its way.
            float ahead = row.Kind switch
            {
                SkillKind.MeleeSpin => 1.5f,
                SkillKind.LeapStrike => 4f,
                SkillKind.FallingStar => 5f,
                SkillKind.BoltFan => 4f,
                SkillKind.GroundWave => 3f,
                _ => 2.5f
            };
            float aside = row.Kind == SkillKind.LeapStrike ? 1.5f : 0f;
            arena.Hold(enemy, new Vector3(EightSkills.Caster.X + aside, 1f, EightSkills.Caster.Z + ahead));
            arena.Step(2);

            // War Cry hits nothing: it is measured by what a Bolt does before it and after it.
            int before = row.Kind == SkillKind.Shout ? BoltDamage(arena, caster, enemy) : 0;
            Answer answer = caster.Cast(key, Vector3.UnitZ, EightSkills.Target(row));
            if (!answer.Accepted)
            {
                failed.Add($"{row.DisplayName} refused ({(answer.Raw == null ? "no answer" : answer.Reason)})");
                continue;
            }

            arena.Step(row.Timing.EndTick + 10);
            if (row.Kind == SkillKind.Shout)
            {
                int after = BoltDamage(arena, caster, enemy);
                if (after <= before)
                {
                    failed.Add($"{row.DisplayName} strengthened nothing (Bolt did {before} before and {after} after)");
                }
            }
            else if (!arena.HitsOn(enemy).Any(hit => hit.Tick >= answer.Start))
            {
                failed.Add($"{row.DisplayName} hit nothing");
            }
        }

        Assert.True(failed.Count == 0, $"R118: without figure and clip: {string.Join("; ", failed)}");
    });

    private static int BoltDamage(Arena arena, Fighter caster, EnemyActor enemy)
    {
        caster.Refresh();
        int seen = arena.HitsOn(enemy).Count();
        caster.MustCast("skill.bolt", Vector3.UnitZ);
        arena.Step(2);
        int damage = arena.HitsOn(enemy).Skip(seen).Sum(hit => hit.Amount);
        Assert.True(damage > 0, "R118: a Bolt at the enemy ahead did no damage, so the shout cannot be measured");
        caster.Refresh();
        return damage;
    }
}
