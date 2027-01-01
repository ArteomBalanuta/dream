using Dream.Tests.Support;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Hits;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R057_AStruckEnemyFlashesTests
{
    [WorldLookFact("R057")]
    public void In_The_First_Frame_A_Struck_Enemy_Is_Drawn_Brighter()
    {
        var body = Measures.MadeUpBody();
        Assert.True(Flashes(Measures.MedianRise(Measures.MadeUp(), Measures.MadeUp(gain: 1.5f), body)),
            "R057: the measure does not take a made-up flash");
        Assert.False(Flashes(Measures.MedianRise(Measures.MadeUp(), Measures.MadeUp(sparks: true), body)),
            "R057: the measure takes a few sparks over the body for a flash");

        Reaction hit = HitRun.For("R057").Hit;
        Assert.True(Flashes(hit.Rise),
            $"R057: looked for a struck wolf drawn brighter in the first frame (median of its {hit.BodyPixels} pixels up by {Measures.FlashRise}); measured {hit.Rise:F3}");
        Assert.True(hit.RestRise <= Measures.RestRise,
            $"R057: looked for the flash to be over after 1 s; the body is still {hit.RestRise:F3} brighter");
    }

    private static bool Flashes(float rise) => rise >= Measures.FlashRise;
}
