using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Quickbar;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R100_TheQuickbarShowsLackOfManaTests
{
    [WorldLookFact("R100")]
    public void A_Slot_Without_Enough_Mana_Draws_Differently()
    {
        // The measure refuses a tile that looks the same with and without mana.
        Assert.NotNull(TileMeasures.NoMana(["tile"], "tile"));

        QuickbarRecording seen = QuickbarRecording.For("R100");
        string? fault = TileMeasures.NoMana(seen.Rest, seen.NoManaRest[^1]);

        Assert.True(fault == null, $"R100: {fault}.");
    }
}
