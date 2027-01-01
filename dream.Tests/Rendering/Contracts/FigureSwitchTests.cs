using Xunit;
using Dream.Rendering.Contracts;
using Dream.Rendering.Outfit;

namespace Dream.Tests.Rendering.Contracts;

// Old or new human figure: the switch read at start, and which villagers follow it.
public class FigureSwitchTests
{
    [Theory]
    [InlineData("1", false, true)]
    [InlineData("1", true, true)]
    [InlineData("0", false, false)]
    [InlineData("0", true, false)]
    [InlineData(null, false, false)]
    [InlineData(null, true, true)]
    [InlineData("", true, true)]
    [InlineData("yes", false, false)]
    [InlineData("yes", true, true)]
    [InlineData(" 1", false, false)]
    public void OnlyOneAndZeroOverrideTheDefault(string? value, bool defaultIsNew, bool expected) =>
        Assert.Equal(expected, FigureSwitch.Parse(value, defaultIsNew));

    [Fact]
    public void TheOldFigureIsTheDefault()
    {
        Assert.False(FigureDefault.IsNew);
        Assert.Equal(FigureDefault.IsNew, FigureSwitch.DefaultIsNew);
    }

    [Fact]
    public void TheSwitchReadsItsVariable() =>
        Assert.Equal(
            FigureSwitch.Parse(Environment.GetEnvironmentVariable("DREAM_NEW_FIGURE"), FigureSwitch.DefaultIsNew),
            FigureSwitch.UseNew);

    [Theory]
    [InlineData("npc.smith", "npcs/human-smith.glb")]
    [InlineData("npc.warden", "npcs/human-warden.glb")]
    [InlineData("npc.vendor", "npcs/human-vendor.glb")]
    [InlineData("no.such.villager", "npcs/human-vendor.glb")]
    [InlineData(null, "npcs/human-vendor.glb")]
    public void AVillagerHasTheNewFigureOnlyWhenItsModelIsThere(string? visualKey, string model)
    {
        List<string> asked = [];

        Assert.True(FigureSwitch.HasVillager(visualKey, path => { asked.Add(path); return true; }));
        Assert.False(FigureSwitch.HasVillager(visualKey, _ => false));

        Assert.Equal([model], asked);
    }

    // No new villager model ships yet, so every villager stays old, whatever the switch says.
    [Theory]
    [InlineData("npc.smith")]
    [InlineData("npc.warden")]
    [InlineData("npc.vendor")]
    [InlineData(null)]
    public void NoVillagerIsNewYet(string? visualKey) => Assert.False(FigureSwitch.UseNewVillager(visualKey));

    [Fact]
    public void AskingAgainAllocatesNothing()
    {
        Ask();

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            Ask();
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    private static void Ask()
    {
        _ = FigureSwitch.UseNew;
        _ = FigureSwitch.UseNewVillager("npc.smith");
        _ = FigureSwitch.UseNewVillager(null);
    }
}
