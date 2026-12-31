using Dream.Tests.Support;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Hits;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R082_EachKindHasItsOwnHurtSoundTests
{
    [WorldLookFact("R082")]
    public void Every_Kind_Makes_A_Shipped_Sound_At_Its_Hurt_That_No_Other_Kind_Makes()
    {
        Assert.Empty(Own.Without([Own.MadeUp("a", "1", "2"), Own.MadeUp("b", "3", "4")], v => v.Hurt));
        Assert.True(Own.Without([Own.MadeUp("a", "1", "2"), Own.MadeUp("b", "1", "1")], v => v.Hurt).Count > 0,
            "R082: the measure takes a shared sound for a kind's own");

        var voices = HitRun.For("R082").Voices;
        Assert.True(voices.Count > 1, $"R082: looked for the kinds of enemies.json; found {voices.Count}");
        var without = Own.Without(voices, v => v.Hurt);
        Assert.True(without.Count == 0,
            $"R082: looked for a shipped hurt sound of its own for each of {voices.Count} kinds; without one: {string.Join(", ", without)}");
    }
}
