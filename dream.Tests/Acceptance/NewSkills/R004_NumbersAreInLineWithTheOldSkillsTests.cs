using Dream.Simulation.Content;
using Dream.Tests.Acceptance.NewSkills.Support.Basics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

// R004: cost, cooldown and damage of the eight lie near the range that the old three span. Rows only.
public sealed class R004_NumbersAreInLineWithTheOldSkillsTests
{
    // The author's own reading, and lenient: War Cry's cooldown is 4 times the longest old one.
    private const double Factor = 5d;

    [NewSkillsAcceptanceFact("R004")]
    public void CostCooldownAndDamageLieWithinFactorFiveOfTheOldThree()
    {
        SkillDefinition[] old = [.. Basic.OldThree.Select(s => Basic.Row("R004", s.Key))];
        SkillDefinition[] eight = [.. Basic.Eight.Select(s => Basic.Row("R004", s.Key))];

        // The measure refuses a cost, a cooldown and a damage that are far off.
        Assert.NotEmpty(OutOfLine(old, [eight[0] with { ManaCost = 500 }]));
        Assert.NotEmpty(OutOfLine(old, [eight[0] with { CooldownTicks = 6400 }]));
        Assert.NotEmpty(OutOfLine(old, [eight[0] with { DamagePercent = 5 }]));

        Basic.None("R004", OutOfLine(old, eight));
    }

    private static List<string> OutOfLine(IReadOnlyList<SkillDefinition> old, IReadOnlyList<SkillDefinition> rows)
    {
        (string What, Func<SkillDefinition, int> Of)[] numbers =
            [("cost", row => row.ManaCost), ("cooldown", row => row.CooldownTicks), ("damage percent", row => row.DamagePercent)];
        List<string> problems = [];
        foreach ((string what, Func<SkillDefinition, int> of) in numbers)
        {
            // Mend does no damage and War Cry need not do any: a 0 there is no number to compare.
            int[] span = [.. old.Select(of).Where(value => value > 0)];
            double least = span.Min() / Factor;
            double most = span.Max() * Factor;
            foreach (SkillDefinition row in rows.Where(row => what != "damage percent" || row.Kind != SkillKind.Shout))
            {
                if (of(row) < least || of(row) > most)
                {
                    problems.Add($"the {what} of {row.Key} is {of(row)}, outside {least:0.#} to {most:0.#}");
                }
            }
        }

        return problems;
    }
}
