using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.History;

public sealed class R147_SharedSplitsComeFirstTests
{
    [WorldLookFact("R147")]
    public void Daylight_Settings_And_The_Effect_Split_Land_Before_The_First_Effect()
    {
        SourceFile[] groundwork =
        [
            MadeUp.Code("Look", "DayLook now = DayLook.At(hour);"),
            MadeUp.Code("Game", "LookSettings.Publish(look);"),
            MadeUp.Code("Rows", "Slider(\"Screen Shake\"); Slider(\"Flashes\");"),
            MadeUp.Code("FxSimulation", "internal sealed partial class FxSimulation"),
            MadeUp.Code("FxSimulation.Fire", "internal sealed partial class FxSimulation"),
        ];
        SourceFile effect = MadeUp.Code("Fire", "Vector3 flame = FirePoints.Flame(light);");
        static string? Rule(IReadOnlyList<Landing> landings) =>
            Order.Fault(landings, [Signs.Daylight, .. Signs.Settings, Signs.Split], Signs.Effects);
        Assert.True(MadeUp.Judge(Rule, groundwork, [effect]) == null, "R147: the measure refuses a good history");
        Assert.True(MadeUp.Judge(Rule, [effect], groundwork) != null, "R147: the measure accepts an effect before the splits");
        Assert.True(MadeUp.Judge(Rule, groundwork[..4]) != null, "R147: the measure accepts an FxSimulation of one file");

        string? fault = Rule(Landings.OfRepository("R147"));

        // Origin: spec 8, "First 2.1 with the settings of 4.5 and the splits of shared files".
        Assert.True(fault == null, $"R147: looked for daylight, settings and the split of FxSimulation no later than the first visible effect, measured: {fault}");
    }
}
