using Dream.Assets;
using Dream.Rendering.Hud;
using Dream.Rendering.Ui;
using Dream.Rendering.Ui.Panels;
using Dream.Simulation.Content;
using Dream.Simulation.Inventory;
using Dream.Tests.Support;
using Xunit;

namespace Dream.Tests.Acceptance.Equipment;

/// <summary>
/// R268 as the user answered it (D-31): the new icons appear in the inventory and the quickbar, and the HUD's
/// layout stays. That each new icon shows its item's design is R129.
/// </summary>
public sealed class DesignHudTests
{
    private const int ItemCount = 65;
    private const int ItemsWithModel = 50;

    [AcceptanceFact("R268")]
    public void TheInventoryAndTheQuickbarShowTheNewIconsInTodaysLayout()
    {
        List<string> problems = [];
        Assert.Equal(ItemCount, DesignHudValues.Items.Length);
        Assert.Equal(ItemsWithModel, DesignHudValues.Items.Count(item => item.IconBefore is not null));
        Assert.Equal(ItemCount, ContentCatalog.Shipped.Items.Count);
        Assert.True(UiSpriteTable.TryLoad(AssetPaths.UiDirectory, out UiSpriteTable? sprites, out string error), error);

        CheckOneSpriteEach(sprites!, problems);
        CheckIconsAreNew(sprites!, problems);
        CheckLayout(problems);

        Assert.True(
            problems.Count == 0,
            $"R268: {problems.Count} failure(s)\n{string.Join('\n', problems.Take(20))}");
    }

    // The inventory window draws the sprite of its row; the quickbar looks a sprite up by the name of its tile.
    // Only an item that can be used binds to the quickbar.
    private static void CheckOneSpriteEach(UiSpriteTable sprites, List<string> problems)
    {
        HudViewBuilder builder = new(sprites, new HudView());
        QuickbarHudState quickbar = new();
        HashSet<UiSprite> seen = [];
        int bound = 0;
        long instance = 0;
        foreach ((string key, _) in DesignHudValues.Items)
        {
            InventoryItemSnapshot item = new(++instance, key, key, "visual", 1, "", Array.Empty<string>());
            PlayerInventorySnapshot inventory = new(
                "tester", 8, 8, [new InventorySlotSnapshot(0, item)],
                Quickbar: [new QuickbarSlotSnapshot(0, QuickbarEntryKind.Item, key)]);
            builder.Refresh(default, inventory);
            HudItemView row = builder.View.Backpack[0];
            if (!row.HasIcon || !sprites.TryGet("item." + key, out UiSprite named) || row.Icon != named)
            {
                problems.Add($"{key}: the inventory shows no sprite item.{key}");
                continue;
            }

            if (!seen.Add(row.Icon))
            {
                problems.Add($"{key}: shares its sprite with another item");
            }

            if (ContentCatalog.Shipped.TryGetItem(key, out ItemDefinition definition) && definition.Use is not null)
            {
                bound++;
                quickbar.ApplyInventory(inventory);
                if (quickbar.IconNameOf(0) != "item." + key)
                {
                    problems.Add($"{key}: the quickbar looks for '{quickbar.IconNameOf(0)}', not item.{key}");
                }
            }
        }

        if (bound == 0)
        {
            problems.Add("no item binds to the quickbar");
        }
    }

    private static void CheckIconsAreNew(UiSpriteTable sprites, List<string> problems)
    {
        UiTexturePixels sheet = UiTexturePixels.Load(Path.Combine(AssetPaths.UiDirectory, "items", "items.png"));
        foreach ((string key, string? before) in DesignHudValues.Items)
        {
            if (before is not null && sprites.TryGet("item." + key, out UiSprite icon)
                && DesignMeasure.PictureHash(sheet.Rgba, sheet.Width, icon.X, icon.Y, icon.W, icon.H) == before)
            {
                problems.Add($"{key}: the sprite is still today's (1fbfac0d)");
            }
        }
    }

    // As at 1fbfac0d, at the two window sizes of 1440 x 1024 (scale 2) and 1920 x 1080 (scale 2.25): the bar, its
    // three groups, the two windows, and the six quickbar tiles.
    private static void CheckLayout(List<string> problems)
    {
        Check(1440, 1024,
            [new(0, 928, 1440, 96), new(0, 928, 398, 96), new(478, 928, 484, 96), new(1042, 928, 398, 96),
                new(1060, 0, 380, 864), new(680, 0, 380, 864)],
            [new(491, 972, 40, 40), new(559, 972, 40, 40), new(620, 972, 40, 40), new(703, 968, 34, 34),
                new(780, 972, 40, 40), new(842, 972, 40, 40)],
            problems);
        Check(1920, 1080,
            [new(0, 972, 1920, 108), new(0, 972, 447.75f, 108), new(688, 972, 544.5f, 108),
                new(1472.25f, 972, 447.75f, 108), new(1492.5f, 0, 427.5f, 972), new(1065, 0, 427.5f, 972)],
            [new(703, 1022, 45, 45), new(779, 1022, 45, 45), new(848, 1022, 45, 45), new(941, 1017, 38, 38),
                new(1028, 1022, 45, 45), new(1098, 1022, 45, 45)],
            problems);
    }

    private static void Check(int width, int height, UiRect[] windows, UiRect[] tiles, List<string> problems)
    {
        UiLayout layout = UiLayout.Create(width, height, 0f);
        UiRect[] windowsNow =
            [layout.Bar, layout.LeftGroup, layout.CentreGroup, layout.RightGroup, layout.Inventory, layout.Character];
        UiRect[] tilesNow = Enumerable.Range(0, QuickbarHudState.SlotCount)
            .Select(slot => QuickbarPanel.TileRect(in layout, slot))
            .ToArray();
        problems.AddRange(DesignMeasure.Moved($"{width}x{height} window rectangle", windows, windowsNow));
        problems.AddRange(DesignMeasure.Moved($"{width}x{height} quickbar tile", tiles, tilesNow));
    }
}
