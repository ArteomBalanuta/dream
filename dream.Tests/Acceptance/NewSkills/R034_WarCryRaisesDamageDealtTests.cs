using Dream.Simulation.Content;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Refusals;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

public sealed class R034_WarCryRaisesDamageDealtTests
{
    // What the caster's attack and Bolt do, what Mend restores and what another player's Bolt takes from the caster.
    private readonly record struct Amounts(int Attack, int Bolt, int Healed, int Taken);

    // D-14: the damage dealt rises by the percent of the content, within 1 for rounding; healing and damage taken stay.
    private static string? Judge(Amounts before, Amounts during, Amounts after, int percent)
    {
        static bool Raised(int was, int now, int by) => Math.Abs(now - (was * (100 + by) / 100.0)) <= 1.0;
        List<string> problems = [];
        if (!Raised(before.Attack, during.Attack, percent))
        {
            problems.Add($"an attack did {during.Attack}, {before.Attack} before, {percent}% more expected");
        }

        if (!Raised(before.Bolt, during.Bolt, percent))
        {
            problems.Add($"a Bolt did {during.Bolt}, {before.Bolt} before, {percent}% more expected");
        }

        if (during.Healed != before.Healed)
        {
            problems.Add($"Mend restored {during.Healed}, {before.Healed} before");
        }

        if (during.Taken != before.Taken)
        {
            problems.Add($"a hit on the caster took {during.Taken}, {before.Taken} before");
        }

        if (after != before)
        {
            problems.Add($"after the seconds it is {after}, before it was {before}");
        }

        return problems.Count == 0 ? null : string.Join("; ", problems);
    }

    [NewSkillsAcceptanceFact("R034")]
    public void WarCry_RaisesAttackAndSkillDamage_AndNothingElse()
    {
        Amounts plain = new(100, 120, 35, 47);
        Assert.True(Judge(plain, plain with { Attack = 125, Bolt = 150 }, plain, 25) == null, "R034: the measure refuses a good example");
        SkillDefinition skill = WarCry.Skill("R034");

        Arena.Run("R034", arena =>
        {
            WarCry cry = new(arena);

            // Stands to the side of the caster, so that no enemy is between them.
            Fighter foe = arena.Join("foe", WarCry.Stand - new Vector3(3f, 0f, 0f));
            foe.SteadyDamage(40);

            Amounts before = Measure(arena, cry, foe);
            ulong start = cry.Cry();
            cry.StepPastStrike(skill, start);
            Amounts during = Measure(arena, cry, foe);
            cry.StepTo(WarCry.OverAt(skill, start));
            Amounts after = Measure(arena, cry, foe);

            string? problem = Judge(before, during, after, skill.StrengthenPercent);
            Assert.True(problem == null, $"R034: {problem}");
        }, pvp: true);
    }

    private static Amounts Measure(Arena arena, WarCry cry, Fighter foe)
    {
        int attack = cry.Attack();
        int bolt = cry.Bolt();

        Fighter caster = cry.Caster;
        caster.Refresh();
        int max = caster.Combatant.Health.MaxHealth;
        caster.Combatant.Health.SetAuthoritativeState(max - 60, max);
        caster.MustCast("skill.mend");
        int healed = caster.Combatant.Health.CurrentHealth - (max - 60);

        caster.Refresh();
        foe.Refresh();
        caster.Protected = false;
        caster.Seat.ProtectedThroughTick = 0;
        int before = arena.HitsOn(caster).Count();
        foe.MustCast("skill.bolt", Vector3.UnitX);
        Hit[] hits = [.. arena.HitsOn(caster).Skip(before)];
        caster.Protected = true;
        Assert.True(hits.Length == 1, $"R034: another player's Bolt hit the caster {hits.Length} times, once expected");
        return new Amounts(attack, bolt, healed, hits[0].Amount);
    }
}
