using System.Text.Json.Nodes;
using Dream.Assets;
using Dream.Multiplayer.Protocol;
using Dream.Rendering.Hud;
using Dream.Rendering.Ui;
using Dream.Rendering.Ui.Panels;
using Dream.Simulation.Content;
using Dream.Simulation.Inventory;
using Xunit;

namespace Dream.Tests.Rendering.Ui.Panels;

// Bolt and Mend have their own quickbar icons on the HUD sheet: each iconKey names a shipped sprite, so
// the tile draws it and not the two letters that stand in for a skill without art.
public sealed class QuickbarBoltMendIconTests
{
    [Theory]
    [InlineData("skill.bolt")]
    [InlineData("skill.mend")]
    public void TheShippedSpriteTable_ContainsTheSprite_AsOneByOneCell(string key)
    {
        UiSpriteTable table = StatusBarTestData.Table;

        Assert.True(table.TryGet(key, out UiSprite sprite));
        Assert.Equal(UiPage.Hud, sprite.Page);
        Assert.True(table.TryGet("item.potion.health", out UiSprite potion));
        Assert.Equal((potion.W, potion.H), (sprite.W, sprite.H));
    }

    [Theory]
    [InlineData("skill.bolt", 1)]
    [InlineData("skill.mend", 2)]
    public void TheSkill_NamesThatSprite_AsItsIcon(string key, int slot)
    {
        Assert.True(ContentCatalog.Shipped.TryGetSkill(key, out SkillDefinition skill));
        Assert.Equal(key, skill.IconKey);

        Assert.Equal(key, new QuickbarHudState().IconNameOf(slot));
        Assert.True(StatusBarTestData.Table.TryGet(key, out _));
    }

    [Theory]
    [InlineData("skill.bolt", "Bo", 1)]
    [InlineData("skill.mend", "Me", 2)]
    public void TheTile_HasAnIcon_AndDrawsNoLetters(string key, string letters, int slot)
    {
        UiLayout l = UiLayout.Create(1920, 1080, 0f);

        StatusBarRecordingCanvas c = Run(new QuickbarHudState(), l, StatusBarTestData.Table);

        AssertDrawnInTile(c, key, l, slot);
        Assert.DoesNotContain(c.Texts, t => t.Text == letters);
    }

    [Theory]
    [InlineData("skill.bolt", "Bo")]
    [InlineData("skill.mend", "Me")]
    public void AReboundSkill_TakesItsIconAlong(string key, string letters)
    {
        UiLayout l = UiLayout.Create(1920, 1080, 0f);
        QuickbarHudState bar = new();
        bar.ApplyInventory(new PlayerInventorySnapshot(
            "p",
            InventoryConstants.GridColumns,
            InventoryConstants.GridRows,
            [],
            Quickbar:
            [
                .. Enumerable.Range(0, InventoryConstants.QuickbarSlots).Select(i => i == 5
                    ? new QuickbarSlotSnapshot(i, QuickbarEntryKind.Skill, key)
                    : new QuickbarSlotSnapshot(i, QuickbarEntryKind.None, string.Empty))
            ]));

        StatusBarRecordingCanvas c = Run(bar, l, StatusBarTestData.Table);

        AssertDrawnInTile(c, key, l, 5);
        Assert.DoesNotContain(c.Texts, t => t.Text == letters);
    }

    [Fact]
    public void ASkillWithoutASprite_StillDrawsItsLetters()
    {
        UiSpriteTable table = TableWithout("skill.bolt");

        StatusBarRecordingCanvas c = Run(new QuickbarHudState(), UiLayout.Create(1920, 1080, 0f), table);

        Assert.False(table.Contains("skill.bolt"));
        Assert.Contains(c.Texts, t => t.Text == "Bo");
    }

    private static StatusBarRecordingCanvas Run(QuickbarHudState bar, UiLayout l, UiSpriteTable table)
    {
        HudView view = StatusBarTestData.View();
        view.Quickbar = bar;
        view.ManaLevel = 1f;
        view.HealthLevel = 1f;
        StatusBarRecordingCanvas c = new(table, recording: true);
        StatusBarPanel.Build(c, new StatusBarFakeInput(), view, l, table, new StatusBarFakeActions());
        return c;
    }

    private static void AssertDrawnInTile(StatusBarRecordingCanvas c, string key, UiLayout l, int slot)
    {
        UiRect tile = QuickbarPanel.TileRect(l, slot);
        StatusBarCall icon = Assert.Single(c.Sprites(key));
        Assert.InRange(icon.Rect.X, tile.X - 1f, tile.Right);
        Assert.InRange(icon.Rect.Right, tile.X, tile.Right + 1f);
        Assert.InRange(icon.Rect.Y, tile.Y - 1f, tile.Bottom);
        Assert.InRange(icon.Rect.Bottom, tile.Y, tile.Bottom + 1f);
    }

    // The shipped sheets with one HUD sprite left out.
    private static UiSpriteTable TableWithout(string key)
    {
        UiSpriteTable table = new();
        foreach (UiPage page in new[] { UiPage.Window, UiPage.Hud, UiPage.Cursors, UiPage.ItemsCommon, UiPage.Digits })
        {
            string path = Path.ChangeExtension(Path.Combine(AssetPaths.UiDirectory, UiSpriteTable.PagePngPath(page)!), ".json");
            JsonNode root = JsonNode.Parse(File.ReadAllText(path))!;
            if (page == UiPage.Hud)
            {
                root["sprites"]!.AsObject().Remove(key);
            }

            table.AddPage(page, root.ToJsonString(), (int)root["size"]![0]!, (int)root["size"]![1]!);
        }

        return table;
    }
}
