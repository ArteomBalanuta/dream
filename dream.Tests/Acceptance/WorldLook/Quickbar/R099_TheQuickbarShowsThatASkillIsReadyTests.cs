using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Quickbar;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R099_TheQuickbarShowsThatASkillIsReadyTests
{
    [WorldLookFact("R099")]
    public void A_Ready_Slot_Is_Told_From_One_That_Cannot_Be_Used()
    {
        // The measure refuses a ready tile that looks like a cooling one or like one without mana.
        Assert.NotNull(TileMeasures.Ready("tile", "tile", "tile cold"));
        Assert.NotNull(TileMeasures.Ready("tile cold", "tile veil", "tile cold"));

        QuickbarRecording seen = QuickbarRecording.For("R099");
        string? fault = TileMeasures.Ready(seen.Ready, seen.CoolingEarly, seen.NoManaRest[^1]);

        Assert.True(fault == null, $"R099: {fault}.");
    }
}
