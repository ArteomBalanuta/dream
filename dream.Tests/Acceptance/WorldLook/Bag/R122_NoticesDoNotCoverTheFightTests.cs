using Dream.Multiplayer.Protocol;
using Dream.Rendering.Hud;
using Dream.Rendering.LookContracts;
using Dream.Rendering.Ui;
using Dream.Simulation.Inventory;
using Dream.Tests.Support;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Bag;

// Notices do not cover the fight: at every window size nothing a notice draws reaches into the middle third of the
// picture, across and down. The notices are those of loot (four at once, long names), a refused action and a level
// reached, with the bag closed and open. The death screen is a screen of its own (R104 to R107) and is not one.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R122_NoticesDoNotCoverTheFightTests
{
    // The sizes of R094.
    private static readonly (int Width, int Height)[] Sizes =
        [(1280, 720), (1440, 1024), (1920, 1080), (2560, 1440), (3840, 2160)];

    private const string Refusal = "You cannot do that while something is in the way of it";

    [WorldLookFact("R122")]
    public void No_Notice_Reaches_The_Middle_Of_The_Picture()
    {
        ProveTheMeasure();
        Stage.Run("R122", stage =>
        {
            List<string> failed = [];
            foreach ((int width, int height) in Sizes)
            {
                stage.Resize(width, height);
                Vector2i size = stage.Render.ViewportSize;
                Assert.True(size.X == width && size.Y == height, $"R122: asked for {width}x{height} and measured {size.X}x{size.Y}");
                foreach (bool bag in new[] { false, true })
                {
                    stage.Late.Set(stage.Settings, "InventoryVisible", bag);
                    Clear(stage);
                    stage.Step(40);
                    List<HudReader.Quad> before = [.. stage.ReadHud().Quads];
                    Notify(stage);
                    stage.Step(40);
                    HudReader hud = stage.ReadHud();
                    List<HudReader.Quad> added = [.. hud.Quads.Where(q => !before.Any(o => o.Rect == q.Rect && o.Uv == q.Uv))];
                    List<HudReader.Line> lines = hud.Lines();
                    Assert.True(lines.Count(l => l.Text.StartsWith("Looted:", StringComparison.Ordinal)) == 4,
                        $"R122: looked for four loot notices at {width}x{height} and read {string.Join(" | ", lines.Select(l => l.Text))}");
                    Assert.True(lines.Any(l => l.Text.Contains("cannotdothat", StringComparison.Ordinal)),
                        $"R122: looked for the refusal at {width}x{height} and did not read it");
                    stage.Step();
                    int covering = added.Count(q => Covers(q.Rect, width, height));
                    if (covering > 0)
                    {
                        failed.Add($"{width}x{height}{(bag ? " with the bag" : "")}: {covering} pieces");
                    }
                }
            }

            Assert.True(failed.Count == 0, $"R122: looked for notices outside the middle third and measured {string.Join("; ", failed)} in it");
        }, 1280, 720);
    }

    private static LootFeedbackSystem Loot(Stage stage) => stage.Late.Get<LootFeedbackSystem>(stage.Scene, "_lootFeedback");

    private static void Clear(Stage stage)
    {
        Loot(stage).Clear();
        stage.Late.Set(stage.Late.Get(stage.Scene, "_actionFeedback")!, "CurrentRejectionMessage", null);
    }

    private static void Notify(Stage stage)
    {
        object feedback = stage.Late.Get(stage.Scene, "_actionFeedback")!;
        Loot(stage).AddNotices(
            [.. Enumerable.Range(1, 4).Select(i => new LootNotice($"Greatsword of the Long Watch {i}", ItemRarity.Rare, Lost: false))]);
        stage.Late.Set(feedback, "CurrentRejectionMessage", Refusal);
        stage.Late.Set(feedback, "_remainingSeconds", 60f);
        stage.Events.Publish(new FeelMoments.LevelReached(2, stage.Player));
    }

    private static bool Covers(UiRect piece, float width, float height) =>
        piece.X < width * 2f / 3f && piece.Right > width / 3f
        && piece.Y < height * 2f / 3f && piece.Bottom > height / 3f;

    private static void ProveTheMeasure()
    {
        Assert.False(Covers(new UiRect(500f, 100f, 280f, 20f), 1280f, 720f), "R122: a notice at the top is taken for one in the middle");
        Assert.False(Covers(new UiRect(10f, 350f, 300f, 20f), 1280f, 720f), "R122: a notice at the side is taken for one in the middle");
        Assert.True(Covers(new UiRect(500f, 260f, 280f, 20f), 1280f, 720f), "R122: a notice in the middle is not seen");
    }
}
