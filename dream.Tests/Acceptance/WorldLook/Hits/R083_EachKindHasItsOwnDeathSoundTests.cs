using Dream.Tests.Support;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Hits;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R083_EachKindHasItsOwnDeathSoundTests
{
    [WorldLookFact("R083")]
    public void Every_Kind_Makes_A_Shipped_Sound_At_Its_Death_That_No_Other_Kind_Makes()
    {
        Assert.Empty(Own.Without([Own.MadeUp("a", "1", "2"), Own.MadeUp("b", "3", "4")], v => v.Death));
        Assert.True(Own.Without([Own.MadeUp("a", "1", "2"), Own.MadeUp("b", "1", "1")], v => v.Death).Count > 0,
            "R083: the measure takes a shared sound for a kind's own");

        var voices = HitRun.For("R083").Voices;
        Assert.True(voices.Count > 1, $"R083: looked for the kinds of enemies.json; found {voices.Count}");
        var without = Own.Without(voices, v => v.Death);
        Assert.True(without.Count == 0,
            $"R083: looked for a shipped death sound of its own for each of {voices.Count} kinds; without one: {string.Join(", ", without)}");
    }
}
