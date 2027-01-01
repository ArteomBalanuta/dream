using Dream.Simulation.Content;
using Dream.Tests.Acceptance.NewSkills.Support.Strikes;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

public sealed class R023_DashHitsEachEnemyOnceTests
{
    [NewSkillsAcceptanceFact("R023")]
    public void DashStrike_HitsEachEnemyOnItsWayExactlyOnce()
    {
        Assert.Empty(Faults([Field.Example(true, 7), Field.Example(true, 9), Field.Example(false)]));
        Assert.NotEmpty(Faults([Field.Example(true, 7, 8)]));
        Assert.NotEmpty(Faults([Field.Example(true)]));
        Assert.NotEmpty(Faults([Field.Example(true, 7), Field.Example(false, 7)]));

        SkillDefinition skill = Field.Skill("R023", "skill.dash-strike");

        // Off the way by clearly more than half its width, and past its end (the author's own bars).
        Field.NoFaults("R023", Faults(Field.MustCast("R023", skill,
        [
            Field.At("a quarter of the way", skill.Range * 0.25f),
            Field.At("half of the way", skill.Range * 0.5f),
            Field.At("three quarters of the way", skill.Range * 0.75f),
            Field.At("beside the way", skill.Range * 0.5f, (skill.Width * 0.5f) + 1.5f, meant: false),
            Field.At("past the end of the way", skill.Range + (skill.Width * 0.5f) + 1.5f, meant: false)
        ])));
    }

    private static List<string> Faults(IReadOnlyList<Struck> figures)
    {
        List<string> faults = Field.Reach(figures);
        faults.AddRange(figures.Where(f => f.Spot.Meant && f.Ages.Count > 1)
            .Select(f => $"{f.Spot.Name} was hit {f.Ages.Count} times, not once"));
        return faults;
    }
}
