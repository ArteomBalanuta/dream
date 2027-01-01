using Dream.Simulation.Content;
using Dream.Tests.Acceptance.NewSkills.Support.Strikes;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

public sealed class R014_WhirlwindHitsAllAroundTests
{
    [NewSkillsAcceptanceFact("R014")]
    public void Whirlwind_HitsOnEverySideAndNothingOutOfReach()
    {
        Assert.Empty(Field.Reach([Field.Example(true, 10), Field.Example(false)]));
        Assert.NotEmpty(Field.Reach([Field.Example(true), Field.Example(false)]));
        Assert.NotEmpty(Field.Reach([Field.Example(true, 10), Field.Example(false, 10)]));

        SkillDefinition skill = Field.Skill("R014", "skill.whirlwind");

        // Inside the reach and clearly outside it, whatever a body's size adds (the author's own bars).
        Field.NoFaults("R014", Field.Reach(Field.MustCast("R014", skill,
        [
            .. Field.Around(Field.Ground, skill.Radius * 0.7f, meant: true),
            .. Field.Around(Field.Ground, skill.Radius + 1.5f, meant: false)
        ])));
    }
}
