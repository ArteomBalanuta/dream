using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Ground;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R040_EdgesDoNotShimmerTests
{
    [WorldLookFact("R040")]
    public void The_Measure_Takes_A_Smoothed_Edge_And_Refuses_A_Hard_One()
    {
        Shimmer.AssertSmooth("R040", "made-up smoothed edges", [.. Enumerable.Repeat(Shimmer.MadeUpBar(4, 6), 3)]);
        (double jumps, _, int moving) = Shimmer.Measure(Shimmer.MadeUpBar(1, 6));
        Assert.True(moving > 0 && jumps > Shimmer.JumpShareBar,
            $"R040: looked for a measure that refuses a hard edge, measured jumping pixels {jumps:0.00} of {moving}");
    }

    [WorldLookFact("R040")]
    public void The_Edge_Of_A_Cut_Out_Changes_Its_Cover_Smoothly() =>
        Shimmer.AssertSmooth("R040", "cut-outs (ground decals)", Shimmer.CutOuts);
}
