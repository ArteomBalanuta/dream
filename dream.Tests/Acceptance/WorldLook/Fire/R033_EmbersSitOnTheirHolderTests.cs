using OpenTK.Mathematics;
using Dream.Tests.Support;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Fire;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R033_EmbersSitOnTheirHolderTests
{
    [WorldLookFact("R033")]
    public void Embers_Start_On_Torch_Lantern_And_Brazier()
    {
        AssertSits("an example that sits", FireMeasures.Example(0f, Vector3.Zero));
        Assert.True(FireMeasures.SourceDistance(FireMeasures.EmberBirths(FireMeasures.Example(0f, Vector3.UnitY * 0.55f))) > FireMeasures.Reach,
            "R033: the measure refuses embers that start 0.55 m above the resting point");

        FireRun run = FireRun.For("R033");
        AssertSits("the torch", run.Torch);
        // A lantern is closed and may shed none; embers it sheds have to start on it.
        if (FireMeasures.EmberBirths(run.Lantern).Count > 0)
        {
            AssertSits("the lantern", run.Lantern);
        }

        foreach (List<FireFrame> brazier in run.Braziers)
        {
            AssertSits("the brazier", brazier);
        }
    }

    private static void AssertSits(string holder, IReadOnlyList<FireFrame> frames)
    {
        List<Vector3> births = FireMeasures.EmberBirths(frames);
        Assert.True(births.Count > 0, $"R033: looked for new embers at {holder}, found none in {frames.Count} frames");
        float distance = FireMeasures.SourceDistance(births);
        Assert.True(distance <= FireMeasures.Reach,
            $"R033: looked for the source of the embers within 0.1 m of the resting point of {holder}, measured {distance:0.000} m over {births.Count} embers");
    }
}
