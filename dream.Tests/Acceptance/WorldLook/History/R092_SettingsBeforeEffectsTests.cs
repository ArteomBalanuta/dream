using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.History;

public sealed class R092_SettingsBeforeEffectsTests
{
    [WorldLookFact("R092")]
    public void Shake_And_Flash_Settings_Land_Before_What_Uses_Them()
    {
        SourceFile[] settings =
        [
            MadeUp.Code("Game", "LookSettings.Publish(look);"),
            MadeUp.Code("Rows", "Slider(\"Screen Shake\"); Slider(\"Flashes\");"),
        ];
        SourceFile kick = MadeUp.Code("Feel", "_screenKick.Set(shift);");
        SourceFile flash = MadeUp.Code("Hit", "float glow = look.Flashes;");
        static string? Rule(IReadOnlyList<Landing> landings) => Order.Fault(landings, Signs.Settings, [Signs.Kick, Signs.Flash]);
        Assert.True(MadeUp.Judge(Rule, settings, [kick, flash]) == null, "R092: the measure refuses a good history");
        Assert.True(MadeUp.Judge(Rule, [kick], settings) != null, "R092: the measure accepts a kick before the settings");
        Assert.True(MadeUp.Judge(Rule, [flash], settings) != null, "R092: the measure accepts a flash before the settings");

        string? fault = Rule(Landings.OfRepository("R092"));

        // Origin: the requirement; both settings before the first use of ScreenKick and before the first flash.
        Assert.True(fault == null, $"R092: looked for the shake and flash settings in a landing no later than the first ScreenKick and flash, measured: {fault}");
    }
}
