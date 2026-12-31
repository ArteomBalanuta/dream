using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Fades;

[Collection(nameof(RenderThreadAffinityCollection))]
public sealed class R107_LoadingScreenFadesTests
{
    // The nearest thing to a measurement: Game and the title screen draw the loading screen and open a window.
    [WorldLookFact("R107")]
    public void TheLoadingScreenIsUnderAFadeAndASessionLeavesNoneBehind()
    {
        Assert.True(FadeSources.Fades("UiLayers.BeginLayer(loadingAlpha);", "loading"), "R107: the search refuses a loading screen under a fade");
        Assert.False(FadeSources.Fades("LoadingScreenPanel.Build(w, in state);", "loading"), "R107: the search accepts a screen without a fade");

        FadeTakes takes = FadeTakes.Get;
        takes.Require("R107", "end");
        Assert.True(takes.LeftBehind == null, $"R107: looked for a new session without a rest of a fade: {takes.LeftBehind}");

        foreach ((string folder, string name) in new[] { ("Application", "Game"), ("Client/Menu", "MainMenuScene") })
        {
            string source = FadeSources.Read(folder, name);
            Assert.True(source.Contains("LoadingScreenPanel", StringComparison.Ordinal), $"R107: {name} no longer draws LoadingScreenPanel; nothing to look at");
            Assert.True(FadeSources.Fades(source, "loading"), $"R107: looked in the source of {name} for a fade over the loading screen and found none");
        }
    }
}
