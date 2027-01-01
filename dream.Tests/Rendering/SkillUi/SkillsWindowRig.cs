using System.Text.Json.Nodes;
using Dream.Assets;
using Dream.Rendering.Hud;
using Dream.Rendering.SkillUi;
using Dream.Rendering.Ui;
using Dream.Simulation.Content;
using Dream.Simulation.Inventory;
using Dream.Tests.Rendering.Ui.Panels;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.SkillUi;

// The window with a bag, a real input router and the HUD's intent queue, all on the test's own thread. The rects are
// those of the layout: skill rows of 15 u from 44, consumable rows of 9.75 u from 222, in the window at the left edge.
internal sealed class SkillsWindowRig : IDisposable
{
    public const float SkillTop = 44f;
    public const float SkillPitch = 15f;
    public const float BagTop = 222f;
    public const float BagPitch = 9.75f;

    private readonly SkillsWindowState? _before = SkillsWindow.Current;

    public SkillsWindowRig(int width = 1280, int height = 720, float scale = 0f, SkillsWindowState? state = null)
    {
        ClassicHud.Reset();
        Assert.True(UiSpriteTable.TryLoad(AssetPaths.UiDirectory, out UiSpriteTable? table, out string error), error);
        Table = table!;
        Layout = UiLayout.Create(width, height, scale);
        State = state ?? new SkillsWindowState { IsOpen = true };
        SkillsWindow.Current = State;
        Intents = new HudIntentQueue();
        ClassicHud.Intents = Intents;
        Router = new UiInputRouter { LocalFeedback = _ => { } };
        Canvas = new InventoryFakeCanvas(Table) { CharWidth = 7f };
    }

    public UiSpriteTable Table { get; }

    public UiLayout Layout { get; }

    public SkillsWindowState State { get; }

    public HudIntentQueue Intents { get; }

    public UiInputRouter Router { get; }

    public InventoryFakeCanvas Canvas { get; private set; }

    public HudView View { get; } = new();

    // One stack of each consumable kind, in the order given.
    public void Bag(IReadOnlyList<string> kinds, int stack = 1) =>
        View.Inventory = Snapshot([.. kinds.Select((kind, n) => (n, kind, stack))]);

    public static PlayerInventorySnapshot Snapshot(IReadOnlyList<(int Cell, string Kind, int Stack)> items) => new(
        "Tester",
        BagGrid.Columns,
        BagGrid.Rows,
        [.. items.Select(item => new InventorySlotSnapshot(item.Cell, InventoryScene.Item(100 + item.Cell, item.Kind, stack: item.Stack), false))]);

    public static string[] Kinds => [.. ContentCatalog.Shipped.Items.Where(item => item.Use != null).Select(item => item.Key)];

    public UiRect Window => new(0f, 0f, 190f * Layout.Scale, 432f * Layout.Scale);

    public UiRect Units(float x, float y, float w, float h) => Layout.FromUnits(Window, x, y, w, h);

    public UiRect SkillRow(int n) => Units(15f, SkillTop + (n * SkillPitch), 160f, SkillPitch);

    public UiRect BagRow(int n) => Units(15f, BagTop + (n * BagPitch), 160f, BagPitch);

    public Vector2 Tile(int slot) => InventoryScene.Centre(Dream.Rendering.Ui.Panels.QuickbarPanel.TileRect(Layout, slot));

    // One frame in the HUD's order.
    public void Frame(Vector2 pointer, bool down = false)
    {
        Canvas = new InventoryFakeCanvas(Table) { CharWidth = 7f };
        Router.BeginFrame(new UiPointer(pointer, down, false, true));
        SkillsWindow.TakeDrop(Router, Layout);
        SkillsWindow.Build(Canvas, Router, View, Layout, Table);
        SkillsWindow.BuildGhost(Canvas, Router, Layout, Table);
        Router.EndFrame();
    }

    // Presses on from and moves far enough that the drag has begun.
    public void PickUp(Vector2 from)
    {
        Frame(from);
        Frame(from);
        Frame(from, down: true);
        Frame(from + new Vector2(12f, 0f), down: true);
    }

    public void DropAt(Vector2 to)
    {
        Frame(to, down: true);
        Frame(to);
    }

    // The shipped content with one more potion, for an eighth row.
    public static ContentCatalog WithAnEighthKind()
    {
        string folder = Directory.CreateTempSubdirectory("dream-skills-window").FullName;
        try
        {
            foreach (string file in Directory.GetFiles(AssetPaths.Config("content")))
            {
                File.Copy(file, Path.Combine(folder, Path.GetFileName(file)));
            }

            string path = Path.Combine(folder, "items.json");
            JsonNode root = JsonNode.Parse(File.ReadAllText(path), null, new() { CommentHandling = System.Text.Json.JsonCommentHandling.Skip })!;
            JsonArray items = root["items"]!.AsArray();
            JsonNode extra = items.Single(item => (string?)item!["key"] == "potion.mana")!.DeepClone();
            extra["key"] = "potion.extra";
            extra["displayName"] = "Greater Healing Draughts";
            items.Add(extra);
            File.WriteAllText(path, root.ToJsonString());
            return ContentCatalog.LoadFromDirectory(folder);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    public void Dispose()
    {
        SkillsWindow.Current = _before;
        ClassicHud.Reset();
    }
}
