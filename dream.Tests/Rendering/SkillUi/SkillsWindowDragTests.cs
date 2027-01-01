using Dream.Multiplayer.Protocol;
using Dream.Rendering.Hud;
using Dream.Rendering.SkillUi;
using Dream.Rendering.Ui;
using Dream.Rendering.Ui.Panels;
using Dream.Simulation.Content;
using Dream.Simulation.Inventory;
using Dream.Tests.Rendering.Ui.Panels;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.SkillUi;

public class SkillsWindowDragTests
{
    private static List<QuickbarBindIntent> Drain(HudIntentQueue intents)
    {
        List<QuickbarBindIntent> binds = [];
        while (intents.TryDequeue(out IPlayerActionPayload payload))
        {
            binds.Add(Assert.IsType<QuickbarBindIntent>(payload));
        }

        return binds;
    }

    [Fact]
    public void Any_Entry_Onto_Any_Tile()
    {
        using SkillsWindowRig rig = new();
        string[] kinds = SkillsWindowRig.Kinds;
        rig.Bag(kinds);
        (QuickbarEntryKind Kind, string Key, UiRect Row)[] entries =
        [
            .. ContentCatalog.Shipped.Skills.Select((skill, n) => (QuickbarEntryKind.Skill, skill.Key, rig.SkillRow(n))),
            .. kinds.Select((kind, n) => (QuickbarEntryKind.Item, kind, rig.BagRow(n)))
        ];

        foreach ((QuickbarEntryKind kind, string key, UiRect row) in entries)
        {
            for (int slot = 0; slot < InventoryConstants.QuickbarSlots; slot++)
            {
                rig.PickUp(InventoryScene.Centre(row));
                Assert.True(rig.Router.ActiveDragPayload >= 0, key);
                rig.DropAt(rig.Tile(slot));

                Assert.Equal(new QuickbarBindIntent(slot, kind, key), Assert.Single(Drain(rig.Intents)));
                Assert.Equal(-1, rig.Router.ActiveDragPayload);
            }
        }
    }

    // The whole row takes the drag, not only its icon or its name.
    [Theory]
    [InlineData(16f)]
    [InlineData(174f)]
    public void A_Row_Is_Taken_Up_Anywhere(float x)
    {
        using SkillsWindowRig rig = new();
        rig.Bag(["potion.mana"]);
        rig.PickUp(InventoryScene.Centre(rig.Units(x - 0.5f, SkillsWindowRig.BagTop, 1f, SkillsWindowRig.BagPitch)));
        rig.DropAt(rig.Tile(2));

        Assert.Equal("potion.mana", Assert.Single(Drain(rig.Intents)).Key);
    }

    [Fact]
    public void The_Icon_Follows_And_The_Tile_Gets_A_Rim()
    {
        using SkillsWindowRig rig = new();
        rig.PickUp(InventoryScene.Centre(rig.SkillRow(0)));
        rig.Frame(rig.Tile(3), down: true);

        UiRect tile = QuickbarPanel.TileRect(rig.Layout, 3);
        Assert.Contains(rig.Canvas.Named(ContentCatalog.Shipped.Skills[0].IconKey), call => call.Rect.Contains(rig.Tile(3)));
        Assert.Contains(rig.Canvas.Calls, call => call.Kind == CanvasCallKind.Solid && call.Rect.X == tile.X && call.Rect.Y == tile.Y);
    }

    [Fact]
    public void Drops_That_Bind_Nothing()
    {
        using SkillsWindowRig rig = new();
        rig.Bag(["potion.health"]);
        Vector2 row = InventoryScene.Centre(rig.SkillRow(0));

        // Over the world, over the window and next to a tile.
        foreach (Vector2 to in new[] { new Vector2(700f, 200f), InventoryScene.Centre(rig.BagRow(0)), rig.Tile(0) - new Vector2(0f, 200f) })
        {
            rig.PickUp(row);
            rig.DropAt(to);
            Assert.Equal(0, rig.Intents.Count);
        }

        // Closed on the way: the drop is taken and thrown away.
        rig.PickUp(row);
        rig.State.IsOpen = false;
        rig.DropAt(rig.Tile(1));
        Assert.Equal(0, rig.Intents.Count);
        Assert.Equal(-1, rig.Router.ActiveDragPayload);

        // Closed and opened again on the way.
        rig.State.IsOpen = true;
        rig.PickUp(row);
        rig.State.IsOpen = false;
        rig.State.IsOpen = true;
        rig.DropAt(rig.Tile(1));
        Assert.Equal(0, rig.Intents.Count);

        // A new state knows no drag.
        rig.PickUp(row);
        SkillsWindow.Current = new SkillsWindowState { IsOpen = true };
        rig.DropAt(rig.Tile(1));
        Assert.Equal(0, rig.Intents.Count);
        Assert.Equal(-1, rig.Router.ActiveDragPayload);
    }

    [Fact]
    public void A_Changed_Bag_Does_Not_Swap_The_Entry()
    {
        using SkillsWindowRig rig = new();
        rig.Bag(["potion.health", "potion.mana"]);
        rig.PickUp(InventoryScene.Centre(rig.BagRow(0)));
        rig.Bag(["potion.mana"]);
        rig.DropAt(rig.Tile(4));

        Assert.Equal(new QuickbarBindIntent(4, QuickbarEntryKind.Item, "potion.health"), Assert.Single(Drain(rig.Intents)));
    }

    [Fact]
    public void The_Bag_Keeps_Its_Own_Drag()
    {
        using InventoryScene bag = new();
        using SkillsWindowRig rig = new();
        bag.Items[0] = InventoryScene.Item(1, "potion.health");
        bag.Refresh();
        UiRouterFrames frames = new(rig, bag);

        // The bag's item onto a tile and onto a skill row: never a bind of ours, and the move still works.
        foreach (Vector2 to in new[] { rig.Tile(0), InventoryScene.Centre(rig.SkillRow(1)) })
        {
            frames.Drag(InventoryScene.Centre(bag.Slot(0)), to);
            Assert.Equal(0, rig.Intents.Count);
        }

        int before = bag.Actions.Picked.Count;
        frames.Drag(InventoryScene.Centre(bag.Slot(0)), InventoryScene.Centre(bag.Slot(9)));
        Assert.Equal(before + 1, bag.Actions.Picked.Count);

        // Ours onto a bag cell: the bag's window asks for any payload, and must not get this one.
        frames.Drag(InventoryScene.Centre(rig.SkillRow(0)), InventoryScene.Centre(bag.Slot(9)));
        Assert.Equal(before + 1, bag.Actions.Picked.Count);
        Assert.Equal(0, rig.Intents.Count);
        frames.Drag(InventoryScene.Centre(rig.SkillRow(0)), rig.Tile(5));
        Assert.Equal(1, rig.Intents.Count);
    }

    // Both windows on one router, in the HUD's order.
    private sealed class UiRouterFrames(SkillsWindowRig rig, InventoryScene bag)
    {
        private void Frame(Vector2 pointer, bool down)
        {
            InventoryFakeCanvas canvas = new(rig.Table);
            rig.Router.BeginFrame(new UiPointer(pointer, down, false, true));
            SkillsWindow.TakeDrop(rig.Router, rig.Layout);
            InventoryWindow.Build(canvas, rig.Router, bag.View, rig.Layout, rig.Table, bag.Actions);
            SkillsWindow.Build(canvas, rig.Router, bag.View, rig.Layout, rig.Table);
            SkillsWindow.BuildGhost(canvas, rig.Router, rig.Layout, rig.Table);
            rig.Router.EndFrame();
        }

        public void Drag(Vector2 from, Vector2 to)
        {
            Frame(from, false);
            Frame(from, false);
            Frame(from, true);
            Frame(from + new Vector2(12f, 0f), true);
            Frame(to, true);
            Frame(to, false);
        }
    }
}
