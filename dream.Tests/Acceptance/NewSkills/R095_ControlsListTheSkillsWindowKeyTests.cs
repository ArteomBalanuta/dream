using Dream.Tests.Acceptance.NewSkills.Support.Window;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R095_ControlsListTheSkillsWindowKeyTests
{
    [NewSkillsAcceptanceFact("R095")]
    public void TheListOfControlsNamesTheKeyOfTheSkillsWindow()
    {
        Assert.True(WindowMeasures.ListsTheWindow([new("K", "Skills")], "K"), "R095: the measure refuses a listed key");
        Assert.False(WindowMeasures.ListsTheWindow([new("K", "Menu"), new("L", "Skills")], "K"), "R095: the measure takes any row");

        WindowReading reading = WindowReading.Shared;
        Assert.True(reading.Failure == null, $"R095: the screen could not be looked at: {reading.Failure}");

        // The reading of the drawn screen finds a row that the base has.
        Assert.True(reading.DrawnControls.Any(control => control.Input == "V" && control.Effect.StartsWith("Inventory", StringComparison.Ordinal)),
            $"R095: the Key Bindings screen could not be read ({reading.DrawnControls.Count} rows)");
        Assert.True(reading.Key != null, "R095: no key opens a skills window, so the list of controls has no key to name; rows that "
            + $"speak of skills: {reading.Controls.Count(control => control.Effect.Contains("skill", StringComparison.OrdinalIgnoreCase))}");
        Assert.True(WindowMeasures.ListsTheWindow(reading.Controls, reading.KeyName!),
            $"R095: no row of the list of controls gives {reading.KeyName} to the skills window");
    }
}
