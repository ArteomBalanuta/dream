using Dream.Rendering.Ui;
using Dream.Tests.Support;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Bag;

// The chat box draws with shipped art: with lines in it, at least one sprite of the game's sheets lies under or around
// them that is not there without them. Flat colour is no art. Closed or open, either is enough, and any sprite counts.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R121_ChatUsesTheShippedArtTests
{
    // Own reading, lenient: a frame may stand this far off its words, in pixels.
    private const float Margin = 24f;

    [WorldLookFact("R121")]
    public void The_Chat_Box_Is_Drawn_With_Shipped_Sprites()
    {
        ProveTheMeasure();
        Stage.Run("R121", stage =>
        {
            List<string> seen = [];
            foreach (bool open in new[] { false, true })
            {
                ChatBox.Of(stage).Clear();
                ChatBox.Open(stage, open: false);
                HudReader empty = stage.ReadHud();
                List<HudReader.Piece> without = empty.Sprites();
                List<HudReader.Line> wordsBefore = empty.Lines();
                ChatBox.Say(stage, "first line of the box");
                ChatBox.Say(stage, "second line of the box");
                ChatBox.Open(stage, open);
                HudReader filled = stage.ReadHud();
                List<HudReader.Piece> with = filled.Sprites();
                List<UiRect> words = [.. BagScreen.NewLines(wordsBefore, filled.Lines()).Select(l => l.Rect)];
                Assert.True(words.Count >= 2, $"R121: looked for two chat lines and read {words.Count}");
                stage.Step();
                seen.AddRange(Art(without, with, words));
            }

            Assert.True(seen.Count > 0, "R121: looked for a shipped sprite that the chat box brings, closed or open, and found none");
        });
    }

    private static IEnumerable<string> Art(List<HudReader.Piece> without, List<HudReader.Piece> with, List<UiRect> words) =>
        from piece in with
        where !without.Any(old => old.Name == piece.Name && old.Rect == piece.Rect)
        where piece.Tint.A > 0 && words.Any(w => Near(piece.Rect, w))
        select piece.Name;

    private static bool Near(UiRect piece, UiRect words) =>
        piece.X <= words.Right + Margin && piece.Right >= words.X - Margin
        && piece.Y <= words.Bottom + Margin && piece.Bottom >= words.Y - Margin;

    private static void ProveTheMeasure()
    {
        UiRect words = new(10f, 500f, 100f, 12f);
        HudReader.Piece bar = new("bar", UiPage.Hud, new UiRect(0f, 540f, 960f, 100f), UiColor.White);
        HudReader.Piece frame = new("chat.input.frame", UiPage.Hud, new UiRect(4f, 494f, 200f, 24f), UiColor.White);
        Assert.NotEmpty(Art([bar], [bar, frame], [words]));
        Assert.Empty(Art([bar], [bar], [words]));
        Assert.Empty(Art([bar], [bar, frame with { Rect = new UiRect(600f, 20f, 50f, 50f) }], [words]));
    }
}
