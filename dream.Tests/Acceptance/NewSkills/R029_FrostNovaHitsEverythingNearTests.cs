using Dream.Simulation.Content;
using Dream.Simulation.SkillContracts;
using Dream.Tests.Acceptance.NewSkills.Support.Strikes;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

public sealed class R029_FrostNovaHitsEverythingNearTests
{
    [NewSkillsAcceptanceFact("R029")]
    public void FrostNova_HitsEverythingNearOnEverySideAsItsRingRuns()
    {
        Assert.Empty(Faults(14, 22, [Field.Example(true, 18), Field.Example(false)]));
        Assert.NotEmpty(Faults(14, 22, [Field.Example(true, 40)]));
        Assert.NotEmpty(Faults(14, 22, [Field.Example(true)]));
        Assert.NotEmpty(Faults(14, 22, [Field.Example(true, 18), Field.Example(false, 18)]));

        SkillDefinition skill = Field.Skill("R029", "skill.frost-nova");
        int strike = skill.Timing.TickOf(SkillMarkKind.Strike);
        int full = skill.Timing.TickOf(SkillMarkKind.RingFull);
        Assert.True(strike >= 0 && full >= strike, "R029: the content gives Frost Nova no ring from a strike to its full size");

        // Inside the ring and clearly outside it (the author's own bars).
        Field.NoFaults("R029", Faults(strike, full, Field.MustCast("R029", skill,
        [
            .. Field.Around(Field.Ground, skill.Radius * 0.7f, meant: true),
            .. Field.Around(Field.Ground, skill.Radius + 1.5f, meant: false)
        ])));
    }

    private static List<string> Faults(int strike, int full, IReadOnlyList<Struck> figures)
    {
        List<string> faults = Field.Reach(figures);
        int[] outside = [.. figures.SelectMany(f => f.Ages).Where(age => age < strike || age > full).Distinct()];
        if (outside.Length > 0)
        {
            faults.Add($"hits on ticks {string.Join(", ", outside)}, outside the ring's {strike} to {full}");
        }

        return faults;
    }
}
