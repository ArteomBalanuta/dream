using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Text;

public sealed class R091_FlashSettingGoesFromOffToFullTests
{
    // Bar: the requirement says "from off to full", which LookSettings holds as 0 to 1; 100 is the same in percent.
    private static bool OffToFull(float min, float max) => min == 0f && (max == 1f || max == 100f);

    [WorldLookFact("R091")]
    public void Options_Hold_Flashes_From_Off_To_Full_Across_Save_And_Load()
    {
        string? fault = SettingRows.FaultInTheGame("R091", "flash", OffToFull, "from off (0) to full");
        Assert.True(fault == null, $"R091: {fault}");
    }

    [WorldLookFact("R091")]
    public void Game_Hands_The_Setting_To_The_Next_Frame() => SettingRows.AssertGamePublishes("R091");

    [WorldLookFact("R091")]
    public void The_Measures_Tell_A_Good_Setting_From_A_Bad_One()
    {
        Assert.Null(SettingRows.Fault(SettingRows.MadeUp("Flashes", 0f, 1f, 1f), "flash", OffToFull, "from off to full"));
        Assert.NotNull(SettingRows.Fault(SettingRows.MadeUp("Flashes", 0f, 1f, 1f, saves: false), "flash", OffToFull, "from off to full"));
        Assert.NotNull(SettingRows.Fault(SettingRows.MadeUp("Flashes", 0.5f, 1f, 1f), "flash", OffToFull, "from off to full"));
        Assert.NotNull(SettingRows.Fault(SettingRows.MadeUp("UI Scale", 0f, 1f, 1f), "flash", OffToFull, "from off to full"));
        Assert.True(SettingRows.Publishes("LookSettings.Publish(look);"));
        Assert.False(SettingRows.Publishes("// LookSettings.Publish(look);\n"));
    }
}
