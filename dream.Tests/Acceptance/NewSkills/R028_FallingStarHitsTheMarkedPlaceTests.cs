using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Aiming;
using Dream.Tests.Utilities;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

// R028: after the mark, a burning star falls on the marked place and hits the area. The fire of the star is for the eye;
// here are the mark before it falls and what it hits.
[Collection(RenderThreadAffinityCollection.Name)]
public class R028_FallingStarHitsTheMarkedPlaceTests
{
    private const string Id = "R028";

    [NewSkillsAcceptanceFact(Id)]
    public void AfterTheMark_TheStarHitsTheAreaOfThePlaceAndNothingOutside()
    {
        MarkMeasure.ProveOnExamples(Id);
        Onlooked seen = AimRun.Part<Onlooked>(Id, "the star of another player");

        Vector3[] inside = [.. seen.Hits.Select(h => h.Offset).Where(o => o.Length < seen.Radius).Distinct()];
        Vector3[] outside = [.. seen.Hits.Select(h => h.Offset).Where(o => o.Length >= seen.Radius).Distinct()];
        Assert.True(inside.Length == 2, $"{Id}: of the enemies at the place and at 0.7 of the radius, {inside.Length} were hit");
        Assert.True(outside.Length == 0, $"{Id}: enemies 1.5 m outside the area were hit, at {string.Join(", ", outside)} from the place");
        ulong[] early = [.. seen.Hits.Select(h => h.Tick).Where(t => t < seen.ImpactTick).Distinct()];
        Assert.True(early.Length == 0, $"{Id}: hits fell before the impact on tick {seen.ImpactTick}: on {string.Join(", ", early)}");

        (int tick, Mark at, Mark beside) = seen.Frames[0];
        AimChecks.Draws(Id, $"before the star falls, {tick} ticks after the cast", at, beside);
    }
}
