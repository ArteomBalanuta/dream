using Dream.Tests.Support;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Pages;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R109_TheSettingsScreenIsInTheStyleOfTheGameTests
{
    // The settings the specification (5.3) and the first settings slice name: screen shake, flashes, brightness.
    private static readonly string[] Settings = ["shake", "flash", "bright"];

    [WorldLookFact("R109")]
    public void The_Options_Screen_Uses_The_Shipped_Art_And_Holds_The_Settings_And_No_Developer_Window_Stands_For_It()
    {
        Assert.Empty(Faults((true, true), [], ["Screen Shake", "Flashes", "Brightness"]));
        Assert.Equal(5, Faults((false, false), ["Settings"], ["UI Scale", "Flashes"]).Count);

        OptionsFrame options = Screens.Options("R109");
        PlayLog play = Play.Log("R109");
        Assert.Contains("Settings", play.AdminControl);
        string[] windows = [.. play.Windows["Esc"]];
        List<string> faults = Faults(ShippedArt.In(options.Picture), windows, options.RowLabels);

        Assert.True(faults.Count == 0,
            "R109: looked for an Options screen of the shipped panel and buttons with rows for shake, flashes and brightness, "
            + $"and no ImGui window after Esc; found: {string.Join("; ", faults)}. Rows: {string.Join(", ", options.RowLabels)}");
    }

    private static List<string> Faults((bool Panel, bool Button) art, IReadOnlyList<string> windows, IReadOnlyList<string> labels)
    {
        List<string> faults = ScreenMeasure.Faults(art, windows);
        faults.AddRange(Settings
            .Where(word => !labels.Any(label => label.Contains(word, StringComparison.OrdinalIgnoreCase)))
            .Select(word => $"no row for '{word}'"));
        return faults;
    }
}
