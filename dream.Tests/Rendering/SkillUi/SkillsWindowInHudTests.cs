using Dream.Assets;
using Dream.Client.CameraControl;
using Dream.Client.Input;
using Dream.Client.Menu;
using Dream.Multiplayer.Protocol;
using Dream.Rendering.Hud;
using Dream.Rendering.SkillUi;
using Dream.Rendering.Ui;
using Dream.Rendering.Ui.Menu;
using Dream.Rendering.Ui.Panels;
using Dream.Simulation.Content;
using Dream.Simulation.Inventory;
using Dream.Tests.Rendering.Ui.Panels;
using OpenTK.Mathematics;
using Xunit;
using Keys = OpenTK.Windowing.GraphicsLibraryFramework.Keys;

namespace Dream.Tests.Rendering.SkillUi;

// The window as the classic HUD shows it: through ClassicHud.Build and ClassicHudSurface.Draw. The InventoryScene
// comes first, since it and the rig both reset the HUD's bindings.
public class SkillsWindowInHudTests
{
    // Only the window draws this.
    private const string Heading = "Consumables";

    private sealed class Backend(UiSpriteTable table) : IClassicHudBackend
    {
        public InventoryFakeCanvas Canvas { get; private set; } = new(table);

        public ClassicHudBackendState State => ClassicHudBackendState.Ready;

        public string? FailureReason => null;

        public UiSpriteTable? Sprites => table;

        public IUiCanvas BeginFrame(in UiLayout layout) => Canvas = new InventoryFakeCanvas(table) { CharWidth = 7f };

        public void Submit() { }

        public void Dispose() { }
    }

    private static List<QuickbarBindIntent> Drain(HudIntentQueue intents)
    {
        List<QuickbarBindIntent> binds = [];
        while (intents.TryDequeue(out IPlayerActionPayload payload))
        {
            binds.Add(Assert.IsType<QuickbarBindIntent>(payload));
        }

        return binds;
    }

    private static InventoryScene PotionInTheBag()
    {
        InventoryScene bag = new();
        bag.Items[0] = InventoryScene.Item(1, "potion.health");
        bag.Refresh();
        return bag;
    }

    private static InventoryFakeCanvas Frame(SkillsWindowRig rig, InventoryScene bag, Vector2 pointer, bool down = false)
    {
        InventoryFakeCanvas canvas = new(rig.Table) { CharWidth = 7f };
        rig.Router.BeginFrame(new UiPointer(pointer, down, false, true));
        ClassicHud.Build(canvas, rig.Router, bag.View, rig.Layout, rig.Table, bag.Actions);
        rig.Router.EndFrame();
        return canvas;
    }

    // Presses on from, moves until the drag has begun and lets go over to.
    private static void Drag(SkillsWindowRig rig, InventoryScene bag, Vector2 from, Vector2 to)
    {
        Frame(rig, bag, from);
        Frame(rig, bag, from);
        Frame(rig, bag, from, down: true);
        Frame(rig, bag, from + new Vector2(12f, 0f), down: true);
        Assert.True(rig.Router.ActiveDragPayload >= 0, "no drag began");
        Frame(rig, bag, to, down: true);
        Frame(rig, bag, to);
    }

    [Fact]
    public void The_Window_Stands_Between_Chat_And_Cursor()
    {
        using InventoryScene bag = PotionInTheBag();
        using SkillsWindowRig rig = new();
        ChatHudState chat = new();
        chat.AddServerMessage(ChatChannel.System, null, "a line of chat");
        ClassicHud.Chat = chat;
        Vector2 pointer = new(700f, 200f);

        InventoryFakeCanvas canvas = Frame(rig, bag, pointer);

        int window = canvas.Calls.FindIndex(call => call.Text == Heading);
        int line = canvas.Calls.FindIndex(call => call.Text.Contains("a line of chat", StringComparison.Ordinal));
        Assert.True(line >= 0, "the chat is not drawn");
        Assert.True(window > line, "the window is not above the chat");
        Assert.True(window < canvas.Calls.Count - 1);
        // The cursor comes last.
        Assert.True(canvas.Calls[^1].Rect.Contains(pointer + new Vector2(4f, 4f)));
        Assert.True(rig.State.Hosted);
    }

    [Fact]
    public void A_Closed_Window_Changes_Nothing()
    {
        using InventoryScene bag = PotionInTheBag();
        using SkillsWindowRig rig = new(state: new SkillsWindowState());
        Vector2 pointer = new(700f, 200f);

        List<CanvasCall> closed = Frame(rig, bag, pointer).Calls;
        SkillsWindow.Current = null;
        List<CanvasCall> without = Frame(rig, bag, pointer).Calls;

        Assert.Equal(without, closed);
        Assert.DoesNotContain(closed, call => call.Text == Heading);
    }

    [Fact]
    public void Reset_Forgets_The_Window()
    {
        using SkillsWindowRig rig = new();
        Assert.NotNull(SkillsWindow.Current);

        ClassicHud.Reset();

        Assert.Null(SkillsWindow.Current);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_Drag_Fills_The_Bar(bool bagOpen)
    {
        using InventoryScene bag = PotionInTheBag();
        bag.View.InventoryOpen = bagOpen;
        using SkillsWindowRig rig = new();

        Drag(rig, bag, InventoryScene.Centre(rig.SkillRow(0)), rig.Tile(2));
        Assert.Equal(
            new QuickbarBindIntent(2, QuickbarEntryKind.Skill, ContentCatalog.Shipped.Skills[0].Key),
            Assert.Single(Drain(rig.Intents)));

        Drag(rig, bag, InventoryScene.Centre(rig.BagRow(0)), rig.Tile(3));
        Assert.Equal(new QuickbarBindIntent(3, QuickbarEntryKind.Item, "potion.health"), Assert.Single(Drain(rig.Intents)));
    }

    [Fact]
    public void A_Drop_On_The_Bag_Does_Nothing()
    {
        using InventoryScene bag = PotionInTheBag();
        using SkillsWindowRig rig = new();

        Drag(rig, bag, InventoryScene.Centre(rig.SkillRow(0)), InventoryScene.Centre(bag.Slot(9)));

        Assert.Equal(0, rig.Intents.Count);
        Assert.Empty(bag.Actions.Picked);
        Assert.Equal(-1, rig.Router.ActiveDragPayload);
    }

    private static ClassicHudFrame SurfaceFrame(PlayerInventorySnapshot inventory, Vector2 pointer, bool down) => new()
    {
        Width = InventoryScene.Width,
        Height = InventoryScene.Height,
        ConfiguredScale = 0f,
        Pointer = new UiPointer(pointer, down, false, true),
        InventoryOpen = true,
        Inventory = inventory
    };

    private static void PickUp(ClassicHudSurface surface, PlayerInventorySnapshot inventory, Vector2 from)
    {
        surface.Draw(SurfaceFrame(inventory, from, false));
        surface.Draw(SurfaceFrame(inventory, from, false));
        surface.Draw(SurfaceFrame(inventory, from, true));
        surface.Draw(SurfaceFrame(inventory, from + new Vector2(12f, 0f), true));
        Assert.True(surface.Input.ActiveDragPayload >= 0, "no drag began");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_Changed_Bag_Keeps_The_Windows_Drag(bool inTheFrameOfTheRelease)
    {
        using SkillsWindowRig rig = new();
        ClassicHudSurface surface = new(new Backend(rig.Table));
        surface.Input.LocalFeedback = _ => { };
        PlayerInventorySnapshot before = SkillsWindowRig.Snapshot([(0, "potion.health", 1)]);
        // Loot lands in the bag.
        PlayerInventorySnapshot after = SkillsWindowRig.Snapshot([(0, "potion.health", 1), (1, "potion.mana", 1)]);

        PickUp(surface, before, InventoryScene.Centre(rig.SkillRow(0)));
        PlayerInventorySnapshot held = inTheFrameOfTheRelease ? before : after;
        surface.Draw(SurfaceFrame(held, rig.Tile(3), true));
        surface.Draw(SurfaceFrame(after, rig.Tile(3), false));

        Assert.Equal(
            new QuickbarBindIntent(3, QuickbarEntryKind.Skill, ContentCatalog.Shipped.Skills[0].Key),
            Assert.Single(Drain(rig.Intents)));
    }

    [Fact]
    public void A_Changed_Bag_Still_Cancels_Its_Own_Drag()
    {
        using InventoryScene bag = new();
        using SkillsWindowRig rig = new();
        ClassicHudSurface surface = new(new Backend(rig.Table));
        surface.Input.LocalFeedback = _ => { };
        PlayerInventorySnapshot before = SkillsWindowRig.Snapshot([(0, "potion.health", 1)]);
        PlayerInventorySnapshot after = SkillsWindowRig.Snapshot([(0, "potion.health", 1), (1, "potion.mana", 1)]);

        PickUp(surface, before, InventoryScene.Centre(bag.Slot(0)));
        surface.Draw(SurfaceFrame(after, InventoryScene.Centre(bag.Slot(9)), true));
        Assert.Equal(-1, surface.Input.ActiveDragPayload);
        surface.Draw(SurfaceFrame(after, InventoryScene.Centre(bag.Slot(9)), false));

        surface.TakeRequests(out InventoryHudAction? action, out _);
        Assert.Null(action);
        Assert.Equal(0, rig.Intents.Count);
    }

    [Theory]
    [InlineData(false, "K")]
    [InlineData(true, "L")]
    public void The_Controls_Show_The_Key_That_Counts(bool cameraHoldsK, string expected)
    {
        TacticalCameraSettings settings = cameraHoldsK
            ? TacticalCameraSettings.Default.WithBinding(CameraBindingAction.RotateLeft, CameraBinding.Of(Keys.K))
            : TacticalCameraSettings.Default;
        CameraBindingEditor editor = new(() => settings, next => settings = next);
        Assert.True(UiSpriteTable.TryLoadPages(AssetPaths.UiDirectory, MenuAtlasLoader.Pages, out UiSpriteTable? table, out string error), error);
        InventoryFakeCanvas canvas = new(table!);
        UiInputRouter router = new();
        MenuWidgets widgets = new();
        UiLayout layout = UiLayout.Create(1440, 1024, 0f);

        router.BeginFrame(new UiPointer(new Vector2(-1000f, -1000f), false, false, true));
        widgets.Begin(canvas, router, MenuSkin.From(table!), in layout);
        KeyBindingsPanel.Build(widgets, backdrop: false, editor);
        router.EndFrame();

        // Each text is drawn twice, its shadow first; the opaque one is the text itself.
        List<CanvasCall> texts = [.. canvas.Texts.Where(call => call.Color.A == byte.MaxValue)];
        CanvasCall effect = Assert.Single(texts, call => call.Text == "Skills");
        // The input column of the same row stands to the left of the effect, within 92 units.
        CanvasCall input = Assert.Single(texts, call =>
            MathF.Abs(call.TextPos.Y - effect.TextPos.Y) < 4f * widgets.Scale
            && call.TextPos.X < effect.TextPos.X
            && call.TextPos.X > effect.TextPos.X - (100f * widgets.Scale));
        Assert.Equal(expected, input.Text);
    }
}
