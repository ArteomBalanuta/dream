using Dream.Application;
using Dream.Rendering.Ui;
using Dream.Rendering.Ui.Panels;
using Dream.Simulation.Inventory;
using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;
using OpenTK.Windowing.GraphicsLibraryFramework;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Bag;

// What the bag, tooltip, chat and notice tests share: opening the bag, finding items and their cells, resting the
// pointer on one, and reading what the HUD drew.
internal static class BagScreen
{
    // Long enough for a fade of at most 0.5 s (R104 to R107) to be over.
    private const int SettleFrames = 40;

    public static void OpenBag(Stage stage)
    {
        stage.Late.Set(stage.Settings, nameof(GameSettings.InventoryVisible), true);
        stage.Point(2f, 2f);
        stage.StepUntil("the bag's contents arriving", () => Inventory(stage) is { Slots.Count: > 0 });
        stage.Step(SettleFrames);
    }

    public static PlayerInventorySnapshot? Inventory(Stage stage) =>
        (PlayerInventorySnapshot?)stage.Late.Get(stage.Scene, "_inventory");

    // Gives one item of a rarity and returns its slot once the client has it.
    public static InventorySlotSnapshot Give(Stage stage, string kind, string rarity)
    {
        HashSet<long> before = [.. Inventory(stage)!.Value.Slots.Select(s => s.Item!.Value.ItemInstanceId)];
        stage.Dev($"give {kind} {rarity}");
        InventorySlotSnapshot? found = null;
        stage.StepUntil($"the {rarity} {kind} arriving in the bag", () =>
        {
            found = Inventory(stage)!.Value.Slots
                .Where(s => s.Item is { } item && item.ItemKind == kind && !before.Contains(item.ItemInstanceId))
                .Select(s => (InventorySlotSnapshot?)s)
                .FirstOrDefault();
            return found != null;
        });
        stage.Step(SettleFrames);
        return found!.Value;
    }

    public static InventorySlotSnapshot InBag(Stage stage, string kind)
    {
        InventorySlotSnapshot[] held = [.. Inventory(stage)!.Value.Slots.Where(s => s.Item?.ItemKind == kind)];
        Assert.True(held.Length > 0, $"{stage.Late.Id}: looked for {kind} in the starting bag and found none");
        return held[0];
    }

    public static UiLayout Layout(Stage stage)
    {
        Vector2i size = stage.Render.ViewportSize;
        return UiLayout.Create(size.X, size.Y, 0f);
    }

    // The screen rectangle of bag cell 0..63.
    public static UiRect CellRect(Stage stage, int cell)
    {
        UiLayout layout = Layout(stage);
        return layout.FromUnits(
            layout.Inventory,
            InventoryWindow.BagLeftUnits + (cell % InventoryWindow.BagColumns * InventoryWindow.CellUnits),
            InventoryWindow.BagTopUnits + (cell / InventoryWindow.BagColumns * InventoryWindow.CellUnits),
            InventoryWindow.CellUnits,
            InventoryWindow.CellUnits);
    }

    // The cells an item covers from its anchor cell, by the footprint in the shipped content.
    public static int[] Cells(Stage stage, in InventorySlotSnapshot slot)
    {
        string kind = slot.Item!.Value.ItemKind;
        var definition = Dream.Simulation.Content.ContentCatalog.Shipped.Items.Single(i => i.Key == kind);
        int anchor = slot.SlotIndex;
        return
        [
            .. from row in Enumerable.Range(0, definition.Footprint.Rows)
               from column in Enumerable.Range(0, definition.Footprint.Cols)
               select anchor + (row * InventoryWindow.BagColumns) + column
        ];
    }

    // Which pixels of a rectangle some item icon paints over, from the icons' own alpha, widened by one pixel.
    public static bool[,] IconMask(Stage stage, UiRect area)
    {
        int left = (int)MathF.Floor(area.X);
        int top = (int)MathF.Floor(area.Y);
        int width = (int)MathF.Ceiling(area.Right) - left;
        int height = (int)MathF.Ceiling(area.Bottom) - top;
        bool[,] mask = new bool[width, height];
        UiAtlasStore atlas = stage.Late.Get<UiAtlasStore>(stage.Render, "_uiAtlas");
        foreach (HudReader.Quad quad in stage.ReadHud().Quads)
        {
            if (quad.Page is not (UiPage.ItemsCommon or UiPage.ItemsUncommon or UiPage.ItemsRare)
                || quad.Rect.X >= area.Right || quad.Rect.Right <= area.X
                || quad.Rect.Y >= area.Bottom || quad.Rect.Bottom <= area.Y)
            {
                continue;
            }

            GL.BindTexture(TextureTarget.Texture2D, atlas.GetTexture(quad.Page));
            GL.GetTexLevelParameter(TextureTarget.Texture2D, 0, GetTextureParameter.TextureWidth, out int textureWidth);
            GL.GetTexLevelParameter(TextureTarget.Texture2D, 0, GetTextureParameter.TextureHeight, out int textureHeight);
            byte[] texels = new byte[textureWidth * textureHeight * 4];
            GL.GetTexImage(TextureTarget.Texture2D, 0, PixelFormat.Rgba, PixelType.UnsignedByte, texels);
            GL.BindTexture(TextureTarget.Texture2D, 0);
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    float s = (left + x + 0.5f - quad.Rect.X) / quad.Rect.W;
                    float t = (top + y + 0.5f - quad.Rect.Y) / quad.Rect.H;
                    if (s < 0f || s >= 1f || t < 0f || t >= 1f)
                    {
                        continue;
                    }

                    int u = (int)((quad.Uv.X + (s * (quad.Uv.Z - quad.Uv.X))) * textureWidth);
                    int v = (int)((quad.Uv.Y + (t * (quad.Uv.W - quad.Uv.Y))) * textureHeight);
                    if (texels[(((v * textureWidth) + u) * 4) + 3] > 12)
                    {
                        mask[x, y] = true;
                    }
                }
            }
        }

        bool[,] wide = new bool[width, height];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                for (int dy = -1; dy <= 1; dy++)
                {
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        wide[x, y] |= x + dx >= 0 && x + dx < width && y + dy >= 0 && y + dy < height && mask[x + dx, y + dy];
                    }
                }
            }
        }

        return wide;
    }

    // The lines a tooltip adds: what is read with the pointer on the item and was not there with it away.
    public static List<HudReader.Line> Tooltip(Stage stage, in InventorySlotSnapshot slot)
    {
        stage.Point(2f, 2f);
        stage.Step(SettleFrames);
        List<HudReader.Line> without = stage.ReadHud().Lines();
        stage.Step();
        UiRect cell = CellRect(stage, slot.SlotIndex);
        stage.Point(cell.X + (cell.W * 0.5f), cell.Y + (cell.H * 0.5f));
        stage.Step(SettleFrames);
        List<HudReader.Line> added = NewLines(without, stage.ReadHud().Lines());
        stage.Step();
        Assert.True(added.Count > 0, $"{stage.Late.Id}: looked for a tooltip over {slot.Item!.Value.ItemKind} and read no new line");
        return added;
    }

    public static List<HudReader.Line> NewLines(List<HudReader.Line> before, List<HudReader.Line> after) =>
        [.. after.Where(line => !before.Any(old => old.Text == line.Text
            && Math.Abs(old.Rect.X - line.Rect.X) < 1f && Math.Abs(old.Rect.Y - line.Rect.Y) < 1f))];

    // Whether an item is worn. The main hand has a field of its own; the other wells are in the equipment list.
    public static bool Wears(Stage stage, long itemInstanceId)
    {
        PlayerInventorySnapshot inventory = Inventory(stage)!.Value;
        return inventory.EquippedSlot?.Item?.ItemInstanceId == itemInstanceId
            || inventory.Equipment?.Any(s => s.Item?.ItemInstanceId == itemInstanceId) == true;
    }

    // The main hand's well, in window units.
    private static UiRect MainHand(Stage stage)
    {
        UiLayout layout = Layout(stage);
        return layout.FromUnits(layout.Inventory, 14f, 89f, 40f, 60f);
    }

    // Puts a bag item into the main hand by dragging it there, as a player equips.
    public static void Wield(Stage stage, in InventorySlotSnapshot slot)
    {
        long id = slot.Item!.Value.ItemInstanceId;
        Drag(stage, CellRect(stage, slot.SlotIndex), MainHand(stage));
        stage.StepUntil("the dragged item being worn", () => Wears(stage, id));
        stage.Step(SettleFrames);
    }

    // Drags what the main hand holds into a free part of the bag, so that nothing is worn there.
    public static void EmptyMainHand(Stage stage)
    {
        if (Inventory(stage)!.Value.EquippedSlot?.Item is not { } held)
        {
            return;
        }

        var definition = Dream.Simulation.Content.ContentCatalog.Shipped.Items.Single(i => i.Key == held.ItemKind);
        (int columns, int rows) = (definition.Footprint.Cols, definition.Footprint.Rows);
        HashSet<int> filled = [.. Inventory(stage)!.Value.Slots.SelectMany(s => Cells(stage, s))];
        int anchor = Enumerable.Range(0, InventoryWindow.BagColumns * InventoryWindow.BagRows).First(cell =>
            (cell % InventoryWindow.BagColumns) + columns <= InventoryWindow.BagColumns
            && (cell / InventoryWindow.BagColumns) + rows <= InventoryWindow.BagRows
            && !Enumerable.Range(0, rows).Any(row =>
                Enumerable.Range(0, columns).Any(column => filled.Contains(cell + (row * InventoryWindow.BagColumns) + column))));
        UiRect first = CellRect(stage, anchor);
        Drag(stage, MainHand(stage), new UiRect(first.X, first.Y, first.W * columns, first.H * rows));
        stage.StepUntil("the main hand being emptied", () => Inventory(stage)!.Value.EquippedSlot?.Item == null);
        stage.Step(SettleFrames);
    }

    private static void Drag(Stage stage, UiRect from, UiRect to)
    {
        stage.Point(from.X + (from.W * 0.5f), from.Y + (from.H * 0.5f));
        stage.Step(3);
        stage.Point(from.X + (from.W * 0.5f), from.Y + (from.H * 0.5f), MouseButton.Left);
        stage.Step(3);
        stage.Point(to.X + (to.W * 0.5f), to.Y + (to.H * 0.5f), MouseButton.Left);
        stage.Step(3);
        stage.Point(to.X + (to.W * 0.5f), to.Y + (to.H * 0.5f));
        stage.Step(3);
        stage.Point(2f, 2f);
    }
}
