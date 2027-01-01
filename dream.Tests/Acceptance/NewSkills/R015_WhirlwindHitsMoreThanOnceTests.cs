using Dream.Simulation.Content;
using Dream.Tests.Acceptance.NewSkills.Support.Strikes;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

public sealed class R015_WhirlwindHitsMoreThanOnceTests
{
    [NewSkillsAcceptanceFact("R015")]
    public void Whirlwind_HitsAnEnemyThatStaysInReachMoreThanOnce()
    {
        Assert.Empty(Faults([Field.Example(true, 10, 30)]));
        Assert.NotEmpty(Faults([Field.Example(true, 10)]));
        Assert.NotEmpty(Faults([]));

        SkillDefinition skill = Field.Skill("R015", "skill.whirlwind");
        Field.NoFaults("R015", Faults(Field.MustCast("R015", skill, [Field.At("the enemy in reach", skill.Radius * 0.7f)])));
    }

    // "More than once" is the specification's (2.1).
    private static List<string> Faults(IReadOnlyList<Struck> figures) =>
        figures.Count > 0 && figures.All(f => f.Ages.Count >= 2)
            ? []
            : [$"an enemy that stayed in reach was hit {string.Join(", ", figures.Select(f => f.Ages.Count))} times by one cast, not twice or more"];
}
