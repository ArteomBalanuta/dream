using Dream.Tests.Acceptance.NewSkills.Support.Ground;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R084_ImpactsLeaveFadingGroundTracesTests
{
    [NewSkillsAcceptanceFact("R084")]
    public void AfterAnImpactSomethingLiesThereGetsWeakerAndIsGone()
    {
        Assert.True(Measures.TraceFault([new(0.3f, 0.05f), new(0.2f, 0.02f), new(0.1f, 0.01f), new(0f, 0f)]) == null,
            "R084: the measure refuses a fading trace");
        Assert.True(Measures.TraceFault([new(0f, 0f), new(0f, 0f), new(0f, 0f), new(0f, 0f)]) != null, "R084: the measure accepts bare ground");
        Assert.True(Measures.TraceFault([new(0.3f, 0.05f), new(0.3f, 0.05f), new(0.3f, 0.05f), new(0.3f, 0.05f)]) != null,
            "R084: the measure accepts a trace that stays");

        Looks looks = Looks.Traces("R084");
        List<string> faults = [];
        // The leap's landing, the wave along the ground and the star.
        foreach (string skill in Looks.OnTheGround)
        {
            Cast cast = looks.Casts[skill];
            if (!cast.Accepted)
            {
                faults.Add($"the server refused {skill}: {cast.Refusal}");
            }
            else if (Measures.TraceFault(cast.Trace) is { } fault)
            {
                faults.Add($"{skill}: {fault}");
            }
        }

        Assert.True(faults.Count == 0, $"R084: looked for dust or cracks where each strikes the ground. {string.Join("; ", faults)}");
    }
}
