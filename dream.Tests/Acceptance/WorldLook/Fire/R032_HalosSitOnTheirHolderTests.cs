using OpenTK.Mathematics;
using Dream.Tests.Support;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Fire;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R032_HalosSitOnTheirHolderTests
{
    [WorldLookFact("R032")]
    public void A_Halo_Rests_On_Torch_Lantern_And_Brazier()
    {
        AssertSits("an example that sits", FireMeasures.Example(0f, Vector3.Zero));
        Assert.True(FireMeasures.Nearest(FireMeasures.Example(0f, Vector3.UnitY * 0.8f), s => FireMeasures.IsHalo(s)).All(f => f.Distance > FireMeasures.Reach),
            "R032: the measure refuses a halo 0.8 m above its resting point");

        FireRun run = FireRun.For("R032");
        AssertSits("the torch", run.Torch);
        AssertSits("the lantern", run.Lantern);
        foreach (List<FireFrame> brazier in run.Braziers)
        {
            AssertSits("the brazier", brazier);
        }
    }

    // A halo has to be there at midnight and, at whatever hour it is drawn, to rest.
    private static void AssertSits(string holder, IReadOnlyList<FireFrame> frames)
    {
        List<(float Hour, float Distance)> found = FireMeasures.Nearest(frames, s => FireMeasures.IsHalo(s));
        Assert.True(found.Any(f => f.Hour == 0f), $"R032: looked for a halo at {holder} at midnight, found none");
        (float hour, float distance) = found.MaxBy(f => f.Distance);
        Assert.True(distance <= FireMeasures.Reach,
            $"R032: looked for the halo within 0.1 m of the resting point of {holder}, measured {distance:0.000} m at {hour} h");
    }
}
