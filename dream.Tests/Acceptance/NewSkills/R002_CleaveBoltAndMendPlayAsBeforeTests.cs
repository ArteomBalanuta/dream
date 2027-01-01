using Dream.Simulation.Content;
using Dream.Tests.Acceptance.NewSkills.Support.Basics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

// R002: Cleave, Bolt and Mend stay, with their rows and with what a cast of each does.
public sealed class R002_CleaveBoltAndMendPlayAsBeforeTests
{
    private sealed record Kept(string Key, SkillKind Kind, int ManaCost, int Cooldown, float Range, float Arc, int Percent, int Heal, int Amount);

    // Values of the base: skills.json, and what a cast does with 100 damage and no criticals.
    private static readonly Kept[] Base =
    [
        new("skill.cleave", SkillKind.MeleeArc, 5, 96, 3.5f, 120f, 80, 0, 80),
        new("skill.bolt", SkillKind.RangedBolt, 10, 64, 18f, 0f, 120, 0, 120),
        new("skill.mend", SkillKind.SelfHeal, 15, 320, 0f, 0f, 0, 35, 35)
    ];

    [NewSkillsAcceptanceFact("R002")]
    public void TheRowsAndResultsOfTheOldThreeAreThoseOfTheBase()
    {
        Kept[] rows = [.. Base.Select(kept => RowOf(Basic.Row("R002", kept.Key), kept.Amount))];
        IReadOnlyList<Outcome> played = OldSkills.Play("R002");

        // The measure refuses a dearer Cleave and a Bolt that does less.
        Assert.NotEmpty(Differences([Base[0] with { ManaCost = 6 }, Base[1], Base[2]], played));
        Assert.NotEmpty(Differences(rows, [.. played.Select(o => o.Key == "skill.bolt" ? o with { Amounts = [119] } : o)]));

        Basic.None("R002", Differences(rows, played));
    }

    private static Kept RowOf(SkillDefinition row, int amount) =>
        new(row.Key, row.Kind, row.ManaCost, row.CooldownTicks, row.Range, row.ArcDegrees, row.DamagePercent, row.HealAmount, amount);

    private static List<string> Differences(IReadOnlyList<Kept> rows, IReadOnlyList<Outcome> played)
    {
        List<string> differences = [];
        foreach ((Kept kept, Kept row) in Base.Zip(rows))
        {
            if (row != kept)
            {
                differences.Add($"the row of {kept.Key} is {row}, at the base {kept}");
            }

            Outcome? outcome = played.FirstOrDefault(o => o.Key == kept.Key);
            if (outcome is not { Accepted: true })
            {
                differences.Add($"{kept.Key} was not accepted: {outcome?.Reason}");
            }
            else if (!outcome.Amounts.SequenceEqual([kept.Amount]) || outcome.ManaSpent != kept.ManaCost || outcome.Cooldown != kept.Cooldown)
            {
                differences.Add($"{kept.Key} did {string.Join('+', outcome.Amounts)} for {outcome.ManaSpent} mana with {outcome.Cooldown} "
                    + $"ticks of cooldown, at the base {kept.Amount} for {kept.ManaCost} with {kept.Cooldown}");
            }
        }

        return differences;
    }
}
