using Dream.Tests.Support;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Fire;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R029_FireLightDoesNotSwitchTerracesTests
{
    [WorldLookFact("R029")]
    public void The_Terrace_Beside_A_Brazier_Keeps_Its_Fire_Light()
    {
        Assert.False(FireMeasures.Switches([0.30f, 0.22f, 0.36f]), "R029: the measure refuses a light that only flickers");
        Assert.True(FireMeasures.Switches([0.30f, 0.01f, 0.30f]), "R029: the measure accepts a light that goes out");

        List<float[]> terrace = FireRun.For("R029").Terrace;
        float[][] lit = [.. terrace.Where(FireMeasures.IsLit)];
        Assert.True(lit.Length >= 4,
            $"R029: looked for fire light on the terrace one step above the spawn brazier, found it at {lit.Length} of {terrace.Count} points");
        float[][] switching = [.. lit.Where(FireMeasures.Switches)];
        // The author's reading: a terrace switches when more than a tenth of its lit points do; a blade of grass may.
        float[] worst = switching.MinBy(s => s.Min() / s.Max()) ?? [0f];
        Assert.True(switching.Length <= lit.Length / 10,
            $"R029: {switching.Length} of {lit.Length} lit points on the terrace go out during the flicker, the worst from "
            + $"{worst.Max():0.000} to {worst.Min():0.000}");
    }
}
