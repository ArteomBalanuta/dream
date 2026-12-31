using Dream.Tests.Support;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Pages;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R113_NoPlayerMeetsAPlainDeveloperWindowTests
{
    [WorldLookFact("R113")]
    public void Without_Admin_Rights_No_Key_Moment_Or_Lost_Connection_Opens_An_ImGui_Window()
    {
        Assert.Empty(Faults(new Dictionary<string, string[]> { ["F3"] = [], ["lost connection"] = [] }));
        Assert.Single(Faults(new Dictionary<string, string[]> { ["F3"] = [], ["B"] = ["Build"] }));

        PlayLog play = Play.Log("R113");
        // With admin rights the developer window opens and is seen, so an empty list means that none was drawn.
        Assert.Contains("Settings", play.AdminControl);
        Dictionary<string, string[]> windows = new(play.Windows)
        {
            ["lost connection"] = [.. Screens.SessionEnd("R113").Windows, .. Screens.SessionEndMenu("R113").Windows]
        };
        List<string> faults = Faults(windows);

        Assert.True(faults.Count == 0,
            $"R113: looked for no ImGui window without admin rights after {string.Join(", ", windows.Keys)}; found: "
            + string.Join("; ", faults));
    }

    private static List<string> Faults(Dictionary<string, string[]> windows) =>
        [.. windows.Where(moment => moment.Value.Length > 0).Select(moment => $"{Measures.Say(moment.Value)} after {moment.Key}")];
}
