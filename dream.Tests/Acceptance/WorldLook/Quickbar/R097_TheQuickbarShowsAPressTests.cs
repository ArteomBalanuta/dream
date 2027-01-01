using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Quickbar;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R097_TheQuickbarShowsAPressTests
{
    [WorldLookFact("R097")]
    public void A_Pressed_Slot_Draws_Differently()
    {
        // The measure takes a tile that sinks for a frame and refuses one that stays as it was.
        Assert.Null(TileMeasures.Press(["tile", "tile"], ["tile", "tile sunk", "tile"]));
        Assert.NotNull(TileMeasures.Press(["tile", "tile"], ["tile", "tile"]));

        QuickbarRecording seen = QuickbarRecording.For("R097");

        // Either press will do (own reading, lenient): Cleave without mana, or Mend at full health.
        string? noMana = TileMeasures.Press(seen.NoManaRest, seen.NoManaPressed);
        string? heal = seen.HealRest.Count > 0 ? TileMeasures.Press(seen.HealRest, seen.HealPressed) : "no tile of Mend was found";

        Assert.True(noMana == null || heal == null, $"R097: Cleave with mana 0: {noMana}. Mend at full health: {heal}.");
    }
}
