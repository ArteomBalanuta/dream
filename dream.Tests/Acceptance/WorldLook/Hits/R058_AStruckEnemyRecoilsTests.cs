using Dream.Tests.Support;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Hits;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R058_AStruckEnemyRecoilsTests
{
    [WorldLookFact("R058")]
    public void In_The_First_Frame_A_Struck_Enemy_Is_Displaced_A_Little()
    {
        var body = Measures.MadeUpBody();
        Assert.True(Recoils(Measures.Shift(Measures.MadeUp(), Measures.MadeUp(dx: 4, gain: 1.4f), body)),
            "R058: the measure does not take a made-up recoil of 4 pixels with a flash");
        Assert.False(Recoils(Measures.Shift(Measures.MadeUp(), Measures.MadeUp(gain: 1.5f, sparks: true), body)),
            "R058: the measure takes a flash with sparks for a recoil");

        Reaction hit = HitRun.For("R058").Hit;
        Assert.True(Recoils(hit.Shift),
            $"R058: looked for a struck wolf displaced by {Measures.RecoilLeast} to {Measures.RecoilMost} pixels in the first frame; measured {hit.Shift:F2}");
        Assert.True(hit.RestShift <= Measures.RestShift,
            $"R058: looked for no offset 1 s after the hit; measured {hit.RestShift:F2} pixels");
    }

    private static bool Recoils(float shift) => shift >= Measures.RecoilLeast && shift <= Measures.RecoilMost;
}
