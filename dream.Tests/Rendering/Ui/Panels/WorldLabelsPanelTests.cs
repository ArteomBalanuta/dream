using Dream.Client.Hover;
using Dream.Client.Replication;
using Dream.Client.Scenes;
using Dream.Multiplayer.Protocol;
using Dream.Rendering.Actors;
using Dream.Rendering.Hud;
using Dream.Rendering.Ui;
using Dream.Rendering.Ui.Panels;
using Dream.Simulation.Inventory;
using Dream.Tests.Support;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.Ui.Panels;

public class WorldLabelsPanelTests
{
    private static UiLayout Layout() => UiLayout.Create(1920, 1080, 0f);

    private static HudView ViewWith(params HudWorldLabel[] labels)
    {
        HudView v = StatusBarTestData.View();
        v.Labels = labels;
        return v;
    }

    // 13 px times the layout's text scale: the line height the panel stacks its boxes by. The fake
    // canvas ignored the scale until the typography pass, so these were all measured at scale 1.
    private static float LineHeight() => UiFontSetup.BodyPixels * Layout().TextScale;

    private static float CharWidth() => 7f * Layout().TextScale;

    private static float Hair()
    {
        UiLayout l = Layout();
        return UiText.ShadowPx(in l);
    }

    private static StatusBarRecordingCanvas Run(HudView v, bool recording = true)
    {
        StatusBarRecordingCanvas c = new(StatusBarTestData.Table, recording) { TextScale = Layout().TextScale };
        WorldLabelsPanel.Build(c, v, Layout());
        return c;
    }

    [Fact]
    public void APlate_DrawsItsNameAboveItsHintAndStandsOnTheAnchor()
    {
        StatusBarRecordingCanvas c = Run(ViewWith(new HudWorldLabel(new Vector2(500f, 300f), "Slime", "HP 4/10")));

        StatusBarCall name = c.Texts.Last(t => t.Text == "Slime");
        StatusBarCall hint = c.Texts.Last(t => t.Text == "HP 4/10");
        Assert.True(hint.TextPos.Y >= name.TextPos.Y + LineHeight());
        Assert.InRange(hint.TextPos.Y + LineHeight(), 300f - (3f * Hair()), 300f);
        Assert.Equal(500f, name.TextPos.X + ("Slime".Length * CharWidth() * 0.5f), 0);
        Assert.Empty(c.Sprites("hud.slab.normal"));
        Assert.DoesNotContain(c.Calls, x => x.Kind != StatusBarCallKind.Text);
    }

    [Fact]
    public void ALevelAboveZero_IsWrittenAfterTheName()
    {
        StatusBarRecordingCanvas c = Run(ViewWith(new HudWorldLabel(new Vector2(500f, 300f), "Wolf", "", Level: 5)));

        Assert.Equal("Wolf Lv 5", c.Texts.Last().Text);
    }

    [Fact]
    public void ALongName_IsCutAndItsLevelKept()
    {
        StatusBarRecordingCanvas c = Run(ViewWith(new HudWorldLabel(new Vector2(500f, 300f), new string('x', 500), "", Level: 12)));

        string drawn = c.Texts.Last().Text!;
        Assert.EndsWith(" Lv 12", drawn);
        Assert.True(drawn.Length * CharWidth() <= WorldLabelsPanel.MaxWidthUnits * Layout().Scale);
    }

    [Fact]
    public void PercentAndBracesStayLiteralAndLongNamesAreClipped()
    {
        string hostile = "%s{0}" + new string('x', 500);
        StatusBarRecordingCanvas c = Run(ViewWith(new HudWorldLabel(new Vector2(500f, 300f), hostile, "")));

        string drawn = c.Texts.Last().Text!;
        Assert.StartsWith("%s{0}xxx", drawn);
        Assert.True(drawn.Length * CharWidth() <= WorldLabelsPanel.MaxWidthUnits * 2.25f);
        Assert.True(drawn.Length < hostile.Length);
        Assert.All(c.Texts, t => Assert.Equal(drawn, t.Text));
    }

    [Fact]
    public void OffScreenAndNonFiniteLabelsAreSkipped()
    {
        StatusBarRecordingCanvas c = Run(ViewWith(
            new HudWorldLabel(new Vector2(-5000f, 100f), "Far left", "x"),
            new HudWorldLabel(new Vector2(float.NaN, 100f), "NaN", "x"),
            new HudWorldLabel(new Vector2(100f, 5000f), "Below", "x")));

        Assert.Empty(c.Calls);
    }

    [Fact]
    public void OverlappingPlate_MovesUp()
    {
        StatusBarRecordingCanvas c = Run(ViewWith(
            new HudWorldLabel(new Vector2(500f, 300f), "Wolf", "10/10"),
            new HudWorldLabel(new Vector2(505f, 302f), "Dire Wolf", "20/20")));

        float y = c.Texts.Last(t => t.Text == "Dire Wolf").TextPos.Y;
        Assert.True(y <= 302f, $"the second plate, anchored at y=302, was drawn at y={y}");
        float below = c.Texts.Last(t => t.Text == "20/20").TextPos.Y + LineHeight();
        Assert.True(below <= c.Texts.Last(t => t.Text == "Wolf").TextPos.Y, "the second plate must be wholly above the first");
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(WorldLabelsPanel.MaxLabels)]
    public void PlatesOnNearlyOneSpot_NeverOverlap_AndNeverSitBelowTheirPlace(int count)
    {
        HudWorldLabel[] labels = Enumerable.Range(0, count)
            .Select(n => new HudWorldLabel(new Vector2(500f + (n % 3), 900f + (n % 5)), "P" + n, "", BarFill: 0.5f))
            .ToArray();
        StatusBarRecordingCanvas c = Run(ViewWith(labels));

        List<UiRect> bars = OuterBars(c);
        List<UiRect> names = new();
        for (int n = 0; n < count; n++)
        {
            UiRect name = TextRect(c, "P" + n);
            Assert.True(name.Bottom <= labels[n].Screen.Y, $"plate {n} sits below its anchor");
            names.Add(name);
        }

        Assert.Equal(count, bars.Count);
        Assert.All(bars, b => Assert.True(b.Bottom <= 904f));
        AssertDisjoint([.. names, .. bars]);
    }

    [Fact]
    public void APlatePushedPastTheTopEdge_StaysThere()
    {
        StatusBarRecordingCanvas c = Run(ViewWith(
            new HudWorldLabel(new Vector2(500f, 30f), "Wolf", ""),
            new HudWorldLabel(new Vector2(500f, 30f), "Dire Wolf", "")));

        Assert.True(c.Texts.Last(t => t.Text == "Dire Wolf").TextPos.Y < 0f);
    }

    [Fact]
    public void LabelsFarApart_AreNotMoved()
    {
        StatusBarRecordingCanvas alone = Run(ViewWith(new HudWorldLabel(new Vector2(900f, 300f), "Dire Wolf", "20/20")));
        StatusBarRecordingCanvas c = Run(ViewWith(
            new HudWorldLabel(new Vector2(300f, 300f), "Wolf", "10/10"),
            new HudWorldLabel(new Vector2(900f, 300f), "Dire Wolf", "20/20")));

        Assert.Equal(alone.Texts.Last(t => t.Text == "Dire Wolf").TextPos, c.Texts.Last(t => t.Text == "Dire Wolf").TextPos);
    }

    [Theory]
    [InlineData(1280, 720)]
    [InlineData(1440, 1024)]
    [InlineData(1920, 1080)]
    public void ABarWithoutAName_IsAllThatIsDrawn_AndIsTwentySixToThirtyUnitsWide(int width, int height)
    {
        UiLayout l = UiLayout.Create(width, height, 0f);
        StatusBarRecordingCanvas c = new(StatusBarTestData.Table) { TextScale = l.TextScale };
        WorldLabelsPanel.Build(c, ViewWith(new HudWorldLabel(new Vector2(500f, 300f), "", "", BarFill: 1f)), l);

        Assert.NotEmpty(c.Calls);
        Assert.DoesNotContain(c.Calls, x => x.Kind != StatusBarCallKind.Solid);
        UiRect outer = c.Calls.MaxBy(x => x.Rect.W).Rect;
        Assert.InRange(outer.W, 26f * l.Scale, 30f * l.Scale);
        Assert.InRange(outer.H, 2.5f * l.Scale, 3.5f * l.Scale);
        Assert.InRange(outer.Bottom, 300f - (3f * UiText.ShadowPx(in l)), 300f);
    }

    [Fact]
    public void ABar_DrawsItsFillAndAPalerTrailUpToTheTrailValue()
    {
        StatusBarRecordingCanvas c = Run(ViewWith(new HudWorldLabel(
            new Vector2(500f, 300f), "", "", Relation: HoverDisposition.Hostile, BarFill: 0.25f, BarTrail: 0.75f)));

        // Border, trough, trail, fill.
        StatusBarCall[] solids = c.Calls.Where(x => x.Kind == StatusBarCallKind.Solid).ToArray();
        Assert.Equal(4, solids.Length);
        UiRect well = solids[1].Rect;
        StatusBarCall trail = solids[2];
        StatusBarCall fill = solids[3];
        Assert.Equal(well.W * 0.25f, fill.Rect.W, 1f);
        Assert.Equal(well.X, fill.Rect.X);
        Assert.Equal(fill.Rect.Right, trail.Rect.X);
        Assert.Equal(well.X + (well.W * 0.75f), trail.Rect.Right, 1f);
        Assert.True(trail.Color.R + trail.Color.G + trail.Color.B > fill.Color.R + fill.Color.G + fill.Color.B);
    }

    [Theory]
    [InlineData(0.5f, 0.5f, 3)]
    [InlineData(0.5f, 0.1f, 3)]
    [InlineData(float.NaN, float.NaN, 2)]
    [InlineData(-1f, float.PositiveInfinity, 2)]
    public void ABarWithoutATrail_OrWithBrokenValues_DrawsNoMoreThanItHas(float fill, float trail, int solids)
    {
        StatusBarRecordingCanvas c = Run(ViewWith(new HudWorldLabel(new Vector2(500f, 300f), "", "", BarFill: fill, BarTrail: trail)));

        Assert.Equal(solids, c.Calls.Count(x => x.Kind == StatusBarCallKind.Solid));
    }

    [Fact]
    public void EnemyNpcAndOtherPlayer_HaveThreeDifferentColours_ForNameAndBar()
    {
        StatusBarRecordingCanvas c = Run(ViewWith(
            new HudWorldLabel(new Vector2(300f, 300f), "Wolf", "", Relation: HoverDisposition.Hostile, BarFill: 1f),
            new HudWorldLabel(new Vector2(700f, 300f), "Mara", "", new HudLabelClick(HudLabelClickKind.InteractNpc, 5001)),
            new HudWorldLabel(new Vector2(1100f, 300f), "Ayla", "", Relation: HoverDisposition.Friendly)));

        UiColor enemy = c.Texts.Last(t => t.Text == "Wolf").Color;
        UiColor npc = c.Texts.Last(t => t.Text == "Mara").Color;
        UiColor player = c.Texts.Last(t => t.Text == "Ayla").Color;
        Assert.True(enemy.R > enemy.G + 60 && enemy.R > enemy.B + 60, $"enemy {enemy}");
        Assert.True(player.B > player.R + 60, $"player {player}");
        Assert.Equal(new UiColor(0xF8, 0xF4, 0xE8, 255), npc);
        UiColor bar = c.Calls.Last(x => x.Kind == StatusBarCallKind.Solid).Color;
        Assert.True(bar.R > bar.G + 60 && bar.R > bar.B + 60, $"enemy bar {bar}");
    }

    [Fact]
    public void ManyLabels_AreCappedAndNeverTakeTheRoomOfTheRest()
    {
        HudWorldLabel[] many = Enumerable.Range(0, 100)
            .Select(n => new HudWorldLabel(new Vector2(100f + (n * 15f), 100f + (n % 7 * 60f)), "Label " + n, "1/1"))
            .ToArray();
        StatusBarRecordingCanvas c = Run(ViewWith(many));
        Assert.True(c.Texts.Select(t => t.Text).Where(t => t!.StartsWith("Label ", StringComparison.Ordinal)).Distinct().Count() == WorldLabelsPanel.MaxLabels);

        UiBatch batch = new(BlockGlyphs.Create());
        UiLayout layout = Layout();
        batch.BeginFrame(in layout);
        while (batch.QuadHeadroom >= WorldLabelsPanel.ReserveQuads)
        {
            batch.Solid(new UiRect(0f, 0f, 1f, 1f), UiColor.White);
        }

        int before = batch.QuadCount;
        WorldLabelsPanel.Build(batch, ViewWith(many), layout);

        Assert.Equal(before, batch.QuadCount);
    }

    [Fact]
    public void UndrawnLabels_DoNotUseUpTheCap()
    {
        HudWorldLabel[] labels = Enumerable.Range(0, WorldLabelsPanel.MaxLabels + 10)
            .Select(n => n < WorldLabelsPanel.MaxLabels
                ? new HudWorldLabel(new Vector2(-5000f, 100f), "Off " + n, "1/1")
                : new HudWorldLabel(new Vector2(100f + (n * 40f), 300f), "On " + n, "1/1"))
            .ToArray();
        StatusBarRecordingCanvas c = Run(ViewWith(labels));

        Assert.Equal(10, c.Texts.Select(t => t.Text).Where(t => t!.StartsWith("On ", StringComparison.Ordinal)).Distinct().Count());
        Assert.DoesNotContain(c.Texts, t => t.Text!.StartsWith("Off ", StringComparison.Ordinal));
    }

    [Fact]
    public void EmptyNameAndHealthDrawNothing()
    {
        Assert.Empty(Run(ViewWith(new HudWorldLabel(new Vector2(500f, 300f), "", ""))).Calls);
    }

    // ---- loot labels ----

    private static readonly HudLabelClick Item = new(HudLabelClickKind.PickUpGround, 7);

    private static StatusBarRecordingCanvas RunLive(HudView v, IUiInput? input = null)
    {
        StatusBarRecordingCanvas c = new(StatusBarTestData.Table) { TextScale = Layout().TextScale };
        WorldLabelsPanel.Build(c, input ?? new StatusBarFakeInput(), v, Layout(), new StatusBarPickActions());
        return c;
    }

    [Fact]
    public void ALootLabel_IsOneLineOnADarkPlate()
    {
        StatusBarRecordingCanvas c = RunLive(ViewWith(new HudWorldLabel(new Vector2(500f, 300f), "Torch", "[E] Pick up", Item)));

        StatusBarCall name = c.Texts.Last(t => t.Text == "Torch");
        StatusBarCall hint = c.Texts.Last(t => t.Text == "[E] Pick up");
        Assert.Equal(name.TextPos.Y, hint.TextPos.Y);
        Assert.Equal(300f, name.TextPos.Y);
        Assert.True(hint.TextPos.X >= name.TextPos.X + ("Torch".Length * CharWidth()));
        StatusBarCall plate = c.Calls.First(x => x.Kind == StatusBarCallKind.Solid);
        Assert.True(plate.Color.R < 40 && plate.Color.G < 40 && plate.Color.B < 40 && plate.Color.A > 0);
        Assert.True(plate.Rect.X <= name.TextPos.X && plate.Rect.Right >= hint.TextPos.X + ("[E] Pick up".Length * CharWidth()));
        Assert.True(plate.Rect.Y <= name.TextPos.Y && plate.Rect.Bottom >= name.TextPos.Y + LineHeight());
    }

    [Fact]
    public void AClaimedItem_SaysSoInGreyOnTheSameLine()
    {
        StatusBarRecordingCanvas c = RunLive(ViewWith(new HudWorldLabel(new Vector2(500f, 300f), "Torch", "Claimed", Item, ItemTier.Rare, Dim: true)));

        StatusBarCall name = c.Texts.Last(t => t.Text == "Torch");
        StatusBarCall claimed = c.Texts.Last(t => t.Text == "Claimed");
        Assert.Equal(name.TextPos.Y, claimed.TextPos.Y);
        Assert.Equal(ItemTierStyle.Dim, name.Color);
        Assert.Equal(ItemTierStyle.Dim, claimed.Color);
    }

    [Fact]
    public void EightLootLabelsOnOneSpot_DoNotOverlap_AndEachClickPicksItsOwnItem()
    {
        using InventoryScene scene = new();
        HudView view = new()
        {
            Labels = Enumerable.Range(1, 8)
                .Select(n => new HudWorldLabel(new Vector2(500f, 500f), "Item " + n, "", new HudLabelClick(HudLabelClickKind.PickUpGround, n)))
                .ToArray()
        };
        StatusBarRecordingCanvas c = new(StatusBarTestData.Table) { TextScale = scene.Layout.TextScale };
        StatusBarPickActions actions = new();
        WorldLabelsPanel.Build(c, scene.Input, view, scene.Layout, actions);
        scene.Input.EndFrame();

        List<UiRect> plates = c.Calls.Where(x => x.Kind == StatusBarCallKind.Solid).Select(x => x.Rect).ToList();
        Assert.Equal(8, plates.Count);
        AssertDisjoint(plates);
        for (int n = 1; n <= 8; n++)
        {
            StatusBarCall name = c.Texts.Last(t => t.Text == "Item " + n);
            scene.Input.Pointer = name.TextPos + new Vector2(2f, 2f);
            scene.Input.LeftClick = true;
            WorldLabelsPanel.Build(c, scene.Input, view, scene.Layout, actions);
            scene.Input.EndFrame();
            Assert.Equal((long)n, actions.Pickups.Last());
        }

        Assert.Equal(8, actions.Pickups.Count);
    }

    [Fact]
    public void OnlyDrawnItemLabels_AreMarked_AndTheNextBuildStartsAfresh()
    {
        HudView v = ViewWith(
            new HudWorldLabel(new Vector2(500f, 300f), "Torch", "", Item),
            new HudWorldLabel(new Vector2(-150f, 300f), "Gone", "", new HudLabelClick(HudLabelClickKind.PickUpGround, 8)),
            new HudWorldLabel(new Vector2(900f, 300f), "Mara", "", new HudLabelClick(HudLabelClickKind.InteractNpc, 9)));
        RunLive(v);

        Assert.True(v.IsItemLabelled(7));
        Assert.False(v.IsItemLabelled(8));
        Assert.False(v.IsItemLabelled(9));

        v.Labels = [];
        RunLive(v);
        Assert.False(v.IsItemLabelled(7));
    }

    [Fact]
    public void Build_AllocatesNothingAfterWarmUp()
    {
        HudView v = ViewWith(
            new HudWorldLabel(new Vector2(500f, 300f), "Slime", "", Level: 4, BarFill: 0.4f, BarTrail: 0.8f),
            new HudWorldLabel(new Vector2(900f, 400f), "Torch", "[E] Pick up", Item),
            new HudWorldLabel(new Vector2(900f, 600f), "Mara", "[E] Talk", new HudLabelClick(HudLabelClickKind.InteractNpc, 9)));
        UiLayout l = Layout();
        StatusBarRecordingCanvas c = new(StatusBarTestData.Table, recording: false) { TextScale = l.TextScale };
        StatusBarFakeInput input = new();
        StatusBarPickActions actions = new();

        for (int i = 0; i < 3; i++)
        {
            WorldLabelsPanel.Build(c, input, v, l, actions);
        }

        long bytes = Dream.Tests.Utilities.AllocationAssert.AtMost(0, () =>
        {
            WorldLabelsPanel.Build(c, input, v, l, actions);
        });

        Assert.Equal(0L, bytes);
        Assert.True(c.Count > 10);
    }

    // The hint follows the hovered item. A label must not move when it gets the hint, or it leaves the
    // pointer, loses the hint, drops back and repeats, and a press and release rarely both find it.
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void AHoveredLootLabel_StaysUnderThePointerWhenItGetsTheHint_AndTakesTheClick(int pressDelay)
    {
        ClientGroundItemCache ground = new();
        GroundItemSnapshot At(long id, float x) => new(id, "tool.torch", ItemRarity.Common, new Vector3(x, 0f, 0f), 0, 0);
        ground.Apply(new ServerGroundItems(true, [At(1, 0.5f), At(2, 1f), At(3, 1.5f)], []));
        ClientNpcCache npcs = new();
        UiLayout l = Layout();
        // Item 1 is far off; 2 and 3 are side by side, not touching while neither has the hint.
        float apart = (5 * CharWidth()) + 30f;
        Vector2 Screen(long id) => id == 1 ? new(300f, 300f) : new(id == 2 ? 900f : 900f + apart, 500f);
        UiInputRouter input = new();
        StatusBarPickActions picks = new();
        HudView v = new();

        StatusBarRecordingCanvas Frame(UiPointer pointer)
        {
            HudLabelClick last = v.HoveredLabel;
            HoverTargetId hovered = last.Kind == HudLabelClickKind.PickUpGround ? new(HoverKind.GroundItem, last.Id) : HoverTargetId.None;
            HoverTargetId target = PlayScene.ChooseInteractTarget(hovered, npcs, ground, Vector3.Zero, 1, 10);
            List<WorldEntityLabel> found = [];
            WorldEntityRenderer.CollectLabels(ground, npcs, Vector3.Zero, 1, 10, target, found);
            v.Labels = found.Select(x => new HudWorldLabel(Screen(x.Click.Id), x.Name, x.Sub, x.Click, x.Tier, x.Dim)).ToArray();
            input.BeginFrame(pointer);
            StatusBarRecordingCanvas c = new(StatusBarTestData.Table) { TextScale = l.TextScale };
            WorldLabelsPanel.Build(c, input, v, l, picks);
            input.EndFrame();
            return c;
        }

        // Items are listed nearest first, so the last name drawn is item 3's.
        Vector2 drawn = Frame(new UiPointer(new Vector2(-1000f, -1000f), false, false, true)).Texts.Last(t => t.Text == "Torch").TextPos;
        Vector2 over = drawn + new Vector2(2.5f * CharWidth(), 5f);
        int press = 20 + pressDelay;
        for (int f = 0; f < 40; f++)
        {
            StatusBarRecordingCanvas c = Frame(new UiPointer(over, f >= press && f < press + 6, false, true));

            float y = c.Texts.Last(t => t.Text == "Torch").TextPos.Y;
            Assert.True(y == drawn.Y, $"frame {f}: the label moved from y={drawn.Y} to y={y}");
            // The router names the hovered widget one frame late, and the hint follows one frame after that.
            Assert.True(f == 0 || v.HoveredLabel.Id == 3, $"frame {f}: the label is not hovered");
            if (f > 1)
            {
                Assert.Equal(y, c.Texts.Last(t => t.Text == WorldEntityRenderer.PickUpHint).TextPos.Y);
            }
        }

        Assert.Equal(3L, Assert.Single(picks.Pickups));
    }

    // A hovered enemy's plate comes or grows under a loot label. The label must not be moved by it, or it
    // drops from under a pointer on its way to it once the pointer leaves the enemy.
    [Theory]
    [InlineData(100, false)]
    [InlineData(60, false)]
    [InlineData(100, true)]
    public void ALootLabelAcrossAHoveredEnemysPlate_StaysPut_AndTakesTheFirstClick(int health, bool targeted)
    {
        UiLayout l = Layout();
        Vector2 anchor = new(900f, 500f);
        // The enemy's body starts this far under the plate's anchor.
        const float BodyGap = 12f;
        UiInputRouter input = new();
        StatusBarPickActions picks = new();
        HudView v = new();
        HealthTrailTracker trails = new();
        WorldActorLabelState wolf = new(Vector3.Zero, "Wolf", "", 7, 3, health, 100, HoverDisposition.Hostile);
        Vector2 pointer = anchor + new Vector2(0f, BodyGap + 20f);
        float onEnemyY = 0f;
        for (int f = 0; f < 40; f++)
        {
            bool onLabel = v.HoveredLabel.Kind == HudLabelClickKind.PickUpGround;
            bool onBody = !onLabel && MathF.Abs(pointer.X - anchor.X) < 40f && pointer.Y > anchor.Y + BodyGap;
            trails.BeginFrame(1f / 60f);
            PlateFocus focus = new(onBody ? 7 : null, targeted ? 7 : null, 1);
            ActorPlate plate = ActorPlateLabels.Prepare(wolf, focus, trails, out float trail);
            trails.EndFrame();
            List<HudWorldLabel> labels = [];
            if (!plate.IsEmpty)
            {
                labels.Add(ActorPlateLabels.Create(wolf, plate, trail, anchor));
            }

            labels.Add(new HudWorldLabel(anchor + new Vector2(0f, -15f), "Torch", onLabel ? WorldEntityRenderer.PickUpHint : "",
                new HudLabelClick(HudLabelClickKind.PickUpGround, 3)));
            v.Labels = labels.ToArray();
            input.BeginFrame(new UiPointer(pointer, f is >= 20 and < 26, false, true));
            StatusBarRecordingCanvas c = new(StatusBarTestData.Table) { TextScale = l.TextScale };
            WorldLabelsPanel.Build(c, input, v, l, picks);
            input.EndFrame();

            float y = c.Texts.Last(t => t.Text == "Torch").TextPos.Y;
            if (f == 9)
            {
                // The pointer leaves the enemy for the label, where it is now drawn.
                onEnemyY = y;
                pointer = new Vector2(anchor.X, y + 5f);
            }
            else if (f > 9)
            {
                Assert.True(y == onEnemyY, $"frame {f}: the label moved from y={onEnemyY} to y={y}");
            }

            // The label's own box, and everything else drawn: the enemy's plate.
            UiRect loot = c.Calls.First(x => x.Kind == StatusBarCallKind.Solid && x.Color.A == 190).Rect;
            List<UiRect> enemy = c.Calls.Where(x => x.Kind == StatusBarCallKind.Solid && x.Color.A == 255).Select(x => x.Rect).ToList();
            if (c.Texts.Any(t => t.Text == "Wolf Lv 3"))
            {
                enemy.Add(TextRect(c, "Wolf Lv 3"));
            }

            Assert.True(f >= 10 || enemy.Count > 0, $"frame {f}: the hovered enemy has no plate");
            Assert.All(enemy, r =>
            {
                Assert.True(r.Bottom <= anchor.Y, $"frame {f}: the plate {r} sits below its anchor");
                Assert.False(r.X < loot.Right && loot.X < r.Right && r.Y < loot.Bottom && loot.Y < r.Bottom, $"frame {f}: the plate {r} overlaps the label {loot}");
            });
        }

        Assert.Equal(3L, Assert.Single(picks.Pickups));
    }

    // The room kept for the hint is not drawn: the plate is as wide as the text on it.
    [Fact]
    public void ALootLabelWithoutTheHint_HasAPlateNoWiderThanItsName()
    {
        StatusBarRecordingCanvas c = RunLive(ViewWith(new HudWorldLabel(new Vector2(500f, 300f), "Torch", "", Item)));

        UiRect plate = c.Calls.First(x => x.Kind == StatusBarCallKind.Solid).Rect;
        Assert.Equal((5 * CharWidth()) + (4f * Hair()), plate.W, 0.01f);
        Assert.Equal(500f, plate.X + (plate.W * 0.5f), 0.01f);
    }

    [Fact]
    public void ClaimedLootLabelsSideBySide_KeepTheirPlace()
    {
        float apart = ("Torch Claimed".Length * CharWidth()) + 30f;
        StatusBarRecordingCanvas c = RunLive(ViewWith(
            new HudWorldLabel(new Vector2(500f, 300f), "Torch", "Claimed", Item, Dim: true),
            new HudWorldLabel(new Vector2(500f + apart, 300f), "Rope", "Claimed", new HudLabelClick(HudLabelClickKind.PickUpGround, 8), Dim: true)));

        Assert.Equal(300f, c.Texts.Last(t => t.Text == "Rope").TextPos.Y);
    }

    private sealed class StatusBarPickActions : IHudActions
    {
        public List<long> Pickups { get; } = [];

        public void Inventory(InventoryHudAction action)
        {
        }

        public void CloseInventory()
        {
        }

        public void PickUpGround(long itemInstanceId) => Pickups.Add(itemInstanceId);
    }

    // ---- what was drawn ----

    private static UiRect TextRect(StatusBarRecordingCanvas c, string text) =>
        new(c.Texts.Last(t => t.Text == text).TextPos.X, c.Texts.Last(t => t.Text == text).TextPos.Y, text.Length * CharWidth(), LineHeight());

    // The dark border of each bar: the widest solids.
    private static List<UiRect> OuterBars(StatusBarRecordingCanvas c)
    {
        List<UiRect> solids = c.Calls.Where(x => x.Kind == StatusBarCallKind.Solid).Select(x => x.Rect).ToList();
        float widest = solids.Max(r => r.W);
        return solids.Where(r => r.W == widest).ToList();
    }

    private static void AssertDisjoint(IReadOnlyList<UiRect> rects)
    {
        for (int a = 0; a < rects.Count; a++)
        {
            for (int b = a + 1; b < rects.Count; b++)
            {
                UiRect p = rects[a];
                UiRect q = rects[b];
                Assert.False(p.X < q.Right && q.X < p.Right && p.Y < q.Bottom && q.Y < p.Bottom, $"{p} overlaps {q}");
            }
        }
    }
}
