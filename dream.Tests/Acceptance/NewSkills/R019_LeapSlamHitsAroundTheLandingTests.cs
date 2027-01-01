using Dream.Simulation.Content;
using Dream.Tests.Acceptance.NewSkills.Support.Strikes;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

public sealed class R019_LeapSlamHitsAroundTheLandingTests
{
    [NewSkillsAcceptanceFact("R019")]
    public void LeapSlam_HitsTheEnemiesAroundItsLanding()
    {
        Assert.Empty(Field.Reach([Field.Example(true, 50), Field.Example(false)]));
        Assert.NotEmpty(Field.Reach([Field.Example(true), Field.Example(false)]));
        Assert.NotEmpty(Field.Reach([Field.Example(true, 50), Field.Example(false, 50)]));

        SkillDefinition skill = Field.Skill("R019", "skill.leap-slam");
        Vector3 landing = Field.Ground + (Field.Ahead * MathF.Min(4f, skill.Range * 0.6f));
        int arrive = skill.Timing.TickOf(Dream.Simulation.SkillContracts.SkillMarkKind.Arrive);

        // The figures come to the landing just before the body does: a leap may end before a figure in its way.
        Field.NoFaults("R019", Field.Reach(Field.MustCast("R019", skill,
        [
            .. Field.Around(landing, skill.Radius * 0.7f, meant: true),
            .. Field.Around(landing, skill.Radius + 1.5f, meant: false)
        ], landing, inPlaceAt: arrive - 2)));
    }
}
