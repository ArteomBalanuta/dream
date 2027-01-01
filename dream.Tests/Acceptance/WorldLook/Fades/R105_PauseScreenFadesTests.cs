using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Fades;

public sealed class R105_PauseScreenFadesTests
{
    // The nearest thing to a measurement: Game draws the pause menu and opens a window, so the fade cannot be seen here.
    [WorldLookFact("R105")]
    public void GamePutsThePauseMenuUnderAFade()
    {
        Assert.True(FadeSources.Fades("_pauseFade.Draw(w);", "pause"), "R105: the search refuses a pause menu under a fade");
        Assert.False(FadeSources.Fades("// the pause menu should fade\nPauseMenuPanel.Build(w);", "pause"), "R105: the search accepts a comment");

        string game = FadeSources.Read("Application", "Game");
        Assert.True(game.Contains("PauseMenuPanel", StringComparison.Ordinal), "R105: Game no longer draws PauseMenuPanel; nothing to look at");
        Assert.True(FadeSources.Fades(game, "pause"), "R105: looked in the source of Game for a fade over the pause menu and found none");
    }
}
