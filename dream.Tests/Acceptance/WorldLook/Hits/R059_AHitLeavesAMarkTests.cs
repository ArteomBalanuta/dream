using Dream.Tests.Support;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Hits;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R059_AHitLeavesAMarkTests
{
    [WorldLookFact("R059")]
    public void After_3_Seconds_Something_Of_The_Hit_Is_Still_Drawn()
    {
        Assert.True(new Mark(60, 5, [], null).Seen, "R059: the measure does not take a made-up mark of 60 pixels");
        Assert.False(new Mark(12, 5, [], null).Seen, "R059: the measure takes the noise of the picture for a mark");

        var patch = Measures.Box(Measures.MadeUp(), new OpenTK.Mathematics.Vector2(50, 50), 30, 30);
        Assert.True(Measures.Changed(Measures.MadeUp(), Measures.MadeUp(dx: 8), patch).Count >= Measures.MarkPixels,
            "R059: the measure does not see a made-up change of a picture");
        Assert.Empty(Measures.Changed(Measures.MadeUp(), Measures.MadeUp(), patch));

        Mark mark = HitRun.For("R059").Hit.Mark;
        Assert.True(mark.Seen,
            $"R059: looked for a mark 3 s after a hit on a wolf (a new billboard, or {Measures.MarkPixels} changed pixels over the noise); measured {mark.Pixels} changed pixels, {mark.Noise} without a hit, {mark.Billboards.Count} new billboards");
    }
}
