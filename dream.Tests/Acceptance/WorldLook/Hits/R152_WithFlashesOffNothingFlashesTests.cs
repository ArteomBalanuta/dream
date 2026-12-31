using Dream.Tests.Support;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Hits;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R152_WithFlashesOffNothingFlashesTests
{
    [WorldLookFact("R152")]
    public void With_Flashes_At_0_A_Struck_Enemy_Is_As_Bright_As_Before_And_Mark_And_Sound_Remain()
    {
        var body = Measures.MadeUpBody();
        Assert.True(AsBright(Measures.MedianRise(Measures.MadeUp(), Measures.MadeUp(dx: 0, sparks: true), body)),
            "R152: the measure does not take a made-up hit with sparks and no flash");
        Assert.False(AsBright(Measures.MedianRise(Measures.MadeUp(), Measures.MadeUp(gain: 1.5f), body)),
            "R152: the measure takes a made-up flash");

        Reaction hit = HitRun.For("R152").NoFlash;
        float rise = MathF.Max(hit.Rise, hit.LaterRise);
        Assert.True(AsBright(rise),
            $"R152: looked for a struck wolf no brighter than before with flashes at 0 (at most {Measures.RestRise}); measured {rise:F3}");
        Assert.True(hit.HitSound, "R152: looked for the sound of the hit with flashes at 0; heard none");
        Assert.True(hit.Mark.Seen,
            $"R152: looked for the mark of the hit 3 s later with flashes at 0; measured {hit.Mark.Pixels} changed pixels, {hit.Mark.Noise} without a hit, {hit.Mark.Billboards.Count} new billboards");
    }

    private static bool AsBright(float rise) => rise <= Measures.RestRise;
}
