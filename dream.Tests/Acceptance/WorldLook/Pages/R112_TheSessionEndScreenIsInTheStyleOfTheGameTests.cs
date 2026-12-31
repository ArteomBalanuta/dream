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

        Assert.True(faults.Count == 0,
            "R112: looked for a session-end screen of the shipped panel and buttons, without ImGui and with a way back; found: "
            + string.Join("; ", faults));
    }
}
