using Dream.Tests.Acceptance.NewSkills.Support.Ground;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R081_HitTargetsFlashTests
{
    [NewSkillsAcceptanceFact("R081")]
    public void ATargetThatANewSkillHitsIsDrawnBrighterForAMoment()
    {
        Assert.True(Measures.Flashes(1.5f, 1.02f), "R081: the measure refuses a hit flash");
        Assert.True(!Measures.Flashes(1.02f, 1f) && !Measures.Flashes(1.5f, 1.5f), "R081: the measure accepts no flash, or one that stays");
        // A few sparks over a body leave its middle pixel as it was.
        Assert.True(Measures.Median([1f, 1f, 1f, 3f, 3f]) == 1f, "R081: a few bright pixels pass for a flash");

        Looks looks = Looks.Day("R081");
        List<string> faults = [];
        // War Cry hits nothing.
        foreach (string skill in Looks.Eight.Where(skill => skill != "skill.war-cry"))
        {
            Cast cast = looks.Casts[skill];
            if (!cast.Accepted)
            {
                faults.Add($"the server refused {skill}: {cast.Refusal}");
            }
            else if (cast.Hits == 0 || cast.BodyPixels < 40)
            {
                faults.Add($"{skill} hit {cast.Hits} times a target of which {cast.BodyPixels} pixels are seen");
            }
            else if (!Measures.Flashes(cast.PeakBody, cast.EndBody))
            {
                faults.Add($"{skill}: the target is at most {cast.PeakBody:F2} times as bright after the hit, {cast.EndBody:F2} at the end");
            }
        }

        Assert.True(faults.Count == 0, $"R081: looked for a flash on the target of each hit. {string.Join("; ", faults)}");
    }
}
