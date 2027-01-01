using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Aiming;
using Dream.Tests.Utilities;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

// R136: whether the mark of Falling Star stays between the cast and the impact, and whether others see it. D-21: while
// aiming only the caster has it; from the cast to the impact it lies on the ground for everybody.
[Collection(RenderThreadAffinityCollection.Name)]
public class R136_FallingStarMarkIsSeenByAllUntilImpactTests
{
    private const string Id = "R136";

    [NewSkillsAcceptanceFact(Id)]
    public void AnotherPlayerSeesTheMarkFromTheCastToTheImpact_AndNothingIsSentWhileAiming()
    {
        MarkMeasure.ProveOnExamples(Id);
        Onlooked seen = AimRun.Part<Onlooked>(Id, "the star of another player");
        foreach ((int tick, Mark at, Mark beside) in seen.Frames)
        {
            AimChecks.Draws(Id, $"another player's star, {tick} ticks after the cast", at, beside);
        }

        // With one scene there is no second onlooker while somebody aims; what reaches nobody is what was never sent.
        Aimed aimed = AimRun.Part<Aimed>(Id, "a star on a free place");
        Assert.False(aimed.SentWhileHeld, $"{Id}: the skill was sent while its caster was still aiming");
    }
}
