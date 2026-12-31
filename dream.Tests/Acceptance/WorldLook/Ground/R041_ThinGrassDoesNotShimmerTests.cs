using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Ground;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R041_ThinGrassDoesNotShimmerTests
{
    [WorldLookFact("R041")]
    public void The_Measure_Takes_A_Smoothed_Blade_And_Refuses_One_That_Vanishes()
    {
        Shimmer.AssertSmooth("R041", "made-up blades", [.. Enumerable.Repeat(Shimmer.MadeUpBar(4, 1.5), 3)]);
        (double jumps, double smallest, _) = Shimmer.Measure(Shimmer.MadeUpBar(1, 0.4));
        Assert.True(jumps > Shimmer.JumpShareBar || smallest < Shimmer.SmallestCoverBar,
            $"R041: looked for a measure that refuses a blade without smoothing, measured jumping pixels {jumps:0.00}, smallest cover {smallest:0.00}");
    }

    [WorldLookFact("R041")]
    public void A_Thin_Blade_Changes_Its_Cover_Smoothly_And_Never_Vanishes() =>
        Shimmer.AssertSmooth("R041", "grass tufts", Shimmer.Blades);
}
