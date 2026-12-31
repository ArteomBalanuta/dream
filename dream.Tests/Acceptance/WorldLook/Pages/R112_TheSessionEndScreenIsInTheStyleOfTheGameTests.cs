using Dream.Tests.Support;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Pages;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R112_TheSessionEndScreenIsInTheStyleOfTheGameTests
{
    [WorldLookFact("R112")]
    public void The_Screen_After_A_Session_Ended_Uses_The_Shipped_Art_And_Offers_A_Way_Back()
    {
        // The measure accepts the shipped menu as it is drawn, and refuses an empty picture and today's kind of window.
        Assert.Empty(ScreenMeasure.Faults(ShippedArt.In(Screens.Options("R112").Picture), []));
        Assert.Equal(3, ScreenMeasure.Faults(ShippedArt.In(new Shot(64, 64, new float[64 * 64 * 3])), ["Multiplayer Startup"]).Count);

        ConnectionFrame frame = Screens.SessionEnd("R112");
        List<string> faults = ScreenMeasure.Faults(ShippedArt.In(frame.Picture), frame.Windows);
        if (!frame.Back)
        {
            faults.Add("no click was answered as Back, so there is no way back");
        }


        // The screen with the menu off, then the main menu, which is what a player normally gets.
        MenuFrame menu = Screens.SessionEndMenu("R112");
        List<string> menuFaults = ScreenMeasure.Faults(ShippedArt.In(menu.Picture), menu.Windows);
        if (!menu.Words.Contains(HudReader.Squeeze(Screens.SessionEndReason), StringComparison.Ordinal))
        {
            menuFaults.Add($"the reason is not on the screen, which reads {menu.Words}");
        }

        if (!menu.Back)
        {
            menuFaults.Add("neither Escape nor a click leads back to the first page");
        }

        faults.AddRange(menuFaults.Select(fault => $"in the main menu {fault}"));
        Assert.True(faults.Count == 0,
            "R112: looked for a session-end screen of the shipped panel and buttons, without ImGui and with a way back; found: "
            + string.Join("; ", faults));
    }
}
