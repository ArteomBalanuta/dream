using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Quickbar;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R098_TheQuickbarShowsTheCooldownTests
{
    [WorldLookFact("R098")]
    public void A_Cooling_Slot_Draws_The_Time_Left()
    {
        // The measure refuses a tile that shows no cooldown, and one that only greys out for all of it.
        Assert.NotNull(TileMeasures.Cooldown(["tile"], "tile", "tile"));
        Assert.NotNull(TileMeasures.Cooldown(["tile"], "tile grey", "tile grey"));
        Assert.Null(TileMeasures.Cooldown(["tile"], "tile veil 2", "tile veil 1"));

        QuickbarRecording seen = QuickbarRecording.For("R098");
        string? fault = TileMeasures.Cooldown(seen.Rest, seen.CoolingEarly, seen.CoolingLate);

        Assert.True(fault == null, $"R098: {fault}.");
    }
}
