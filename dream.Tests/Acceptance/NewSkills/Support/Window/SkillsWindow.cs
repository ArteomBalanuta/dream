using Dream.Client.CameraControl;
using Dream.Multiplayer.Sessions;
using Dream.Rendering.Hud;
using Dream.Rendering.Ui;
using Dream.Rendering.Ui.Menu;
using Dream.Rendering.Ui.Panels;
using Dream.Simulation.Content;
using Dream.Simulation.Inventory;
using Dream.Simulation.Runtime;
using OpenTK.Mathematics;
using OpenTK.Windowing.GraphicsLibraryFramework;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills.Support.Window;

// The scene's skills window as a player finds and uses it: a key opens it, the pointer drags out of it.
internal sealed class SkillsWindow(Stage stage)
{
    // The window counts as open when it names at least this many skills: more than any other part of the screen does, and
    // fewer than all eleven, so that a window that shows only some is still found and judged.
    private const int NamedWhenOpen = 6;

    // A window that names six skills draws far more letters than this (own reading).
    private const int QuadsOfAWindow = 40;

    public static IReadOnlyList<SkillDefinition> Skills => ContentCatalog.Shipped.Skills;

    public static IReadOnlyList<ItemDefinition> Consumables => [.. ContentCatalog.Shipped.Items.Where(item => item.Use != null)];

    private int _quadsWhenShut;

    // The key that opened the window; null until one did.
    public Keys? Key { get; private set; }

    // Finds, by pressing the keys the base leaves free, one that opens a window naming the skills. All are pressed at
    // once and then halves of them, as a run on a busy machine has no time to try them one by one.
    public bool FindKey()
    {
        stage.Step(2);
        Assert.True(Named() < NamedWhenOpen, $"{stage.Late.Id}: the screen names the skills before any key was pressed");
        _quadsWhenShut = stage.Hud.QuadCount;
        Keys[] keys = WindowMeasures.KeysFreeAtTheBase;
        if (!Opens(keys))
        {
            return false;
        }

        while (keys.Length > 1)
        {
            Shut(keys);
            Keys[] half = keys[..(keys.Length / 2)];
            if (Opens(half))
            {
                keys = half;
                continue;
            }

            keys = keys[(keys.Length / 2)..];
            Assert.True(Opens(keys), $"{stage.Late.Id}: the window opened for several keys together and for neither half of them");
        }

        Key = keys[0];
        return true;
    }

    public void Open()
    {
        if (Key is Keys key && !Shown())
        {
            Press(key);
        }
    }

    public void Close()
    {
        if (Key is Keys key && Shown())
        {
            Shut(key);
        }
    }

    // What the screen shows now, and for each of these names what appears while the pointer is on it.
    public WindowView Read(params string[] hover)
    {
        stage.Step(2);
        HudReader hud = stage.ReadHud();
        IReadOnlyList<HudReader.Line> lines = hud.Lines();
        IReadOnlyList<HudReader.Piece> sprites = hud.Sprites();
        Dictionary<string, IReadOnlyList<HudReader.Line>> hovered = [];
        foreach (string name in hover)
        {
            if (WindowMeasures.NameLine(lines, name) is HudReader.Line line)
            {
                Vector2 at = WindowMeasures.Centre(line.Rect);
                stage.Point(at.X, at.Y);
                stage.Step(8);
                hovered[name] = [.. stage.ReadHud().Lines().Where(shown => !lines.Any(before => before.Text == shown.Text))];
            }
        }

        stage.Point(0f, 0f);
        stage.Step(2);
        return new WindowView(lines, sprites, hovered);
    }

    // Where an entry is taken up: its icon in the window if there is one, else its name. Null when it is not listed.
    public static Vector2? Handle(WindowView view, string name, string icon)
    {
        if (WindowMeasures.NameLine(view.Lines, name) is not HudReader.Line line)
        {
            return null;
        }

        Vector2 at = WindowMeasures.Centre(line.Rect);
        // The nearest such sprite that is level with the name and not far from it: the quickbar draws icons too.
        float reach = line.Rect.H * 8f;
        Vector2? icons = view.Sprites.Where(sprite => sprite.Name == icon)
            .Select(sprite => (Vector2?)WindowMeasures.Centre(sprite.Rect))
            .Where(centre => Math.Abs(centre!.Value.Y - at.Y) <= line.Rect.H * 2f && Math.Abs(centre.Value.X - at.X) <= reach)
            .OrderBy(centre => Vector2.Distance(centre!.Value, at))
            .FirstOrDefault();
        return icons ?? at;
    }

    // The middle of a quickbar tile.
    public Vector2 Tile(int slot)
    {
        Vector2i size = stage.Render.ViewportSize;
        UiLayout layout = UiLayout.Create(size.X, size.Y, stage.Settings.UiScaleSetting);
        return WindowMeasures.Centre((UiRect)stage.Late.Call(typeof(QuickbarPanel), "TileRect", layout, slot)!);
    }

    // The button goes down on one place, moves and comes up on the other.
    public void Drag(Vector2 from, Vector2 to)
    {
        MoveTo(from);
        stage.Step(2);
        MoveTo(from, MouseButton.Left);
        stage.Step(2);
        MoveTo(Vector2.Lerp(from, to, 0.5f), MouseButton.Left);
        stage.Step();
        MoveTo(to, MouseButton.Left);
        stage.Step(2);
        MoveTo(to);
        stage.Step(2);
    }

    public void Click(Vector2 at)
    {
        MoveTo(at);
        stage.Step(2);
        MoveTo(at, MouseButton.Left);
        stage.Step();
        MoveTo(at);
        stage.Step();
    }

    // Whether the scene's own bar shows this on the slot.
    public bool SceneHolds(int slot, string key) => stage.Late.Get<QuickbarHudState>(stage.Scene, "_quickbarHud").Slot(slot).Key == key;

    // The bar as the server has it for the scene's player.
    public IReadOnlyList<QuickbarSlotSnapshot> Bar() => Inventory().Quickbar ?? ContentCatalog.Shipped.DefaultQuickbar;

    public PlayerInventorySnapshot Inventory()
    {
        PlayerInventorySnapshot? snapshot = stage.World.TryCaptureInventorySnapshot(stage.Seat.SessionId);
        Assert.True(snapshot != null, $"{stage.Late.Id}: the server has no inventory of the scene's player");
        return snapshot!.Value;
    }

    public int InBag(string item) => Inventory().Slots
        .Where(slot => slot.Item?.ItemKind == item)
        .Sum(slot => Math.Max(1, slot.Item!.Value.StackCount));

    // Steps until it has happened or the frames are over; the server answers over loopback in its own time.
    public bool Wait(Func<bool> done, int frames = 40)
    {
        for (int i = 0; i < frames && !done(); i++)
        {
            stage.Step();
            Thread.Sleep(1);
        }

        return done();
    }

    // The server takes 8 bar changes a second after a burst of 16 (InventoryActionBudget), so a test that makes many
    // waits this long after each. Only the server is stepped: a drawn frame costs far more.
    public void Pause() => stage.Arena.Step(SimulationClock.AuthoritativeTicksPerSecond / 8);

    // Makes a slot empty, so that putting something there is seen.
    public void Clear(int slot)
    {
        stage.Bind(slot, "", QuickbarEntryKind.None);
        Assert.True(Wait(() => Bar().Any(entry => entry.Slot == slot && entry.Kind == QuickbarEntryKind.None)),
            $"{stage.Late.Id}: slot {slot + 1} could not be emptied");
        Pause();
    }

    // Drags an entry of the window onto a slot; true when the server's bar then has it there.
    public bool DragOnto(WindowView view, string name, string icon, int slot, QuickbarEntryKind kind, string key)
    {
        if (Handle(view, name, icon) is not Vector2 from)
        {
            return false;
        }

        if (WindowMeasures.Holds(Bar(), slot, kind, key))
        {
            Clear(slot);
        }

        Open();
        Drag(from, Tile(slot));
        bool there = Wait(() => WindowMeasures.Holds(Bar(), slot, kind, key));
        Pause();
        return there;
    }

    // The list of controls as the Key Bindings screen draws it now, and as the game's tables hold it.
    public static List<Control> Controls(Stage stage) => [.. Tables(stage.Late), .. DrawnControls(stage)];

    public static List<Control> Tables(Late late) =>
    [
        .. new[] { "Entries", "CameraEntries" }
            .SelectMany(table => late.Get<(string Input, string Effect)[]>(typeof(KeyBindingsPanel), table))
            .Select(row => new Control(row.Input, row.Effect))
    ];

    // Draws the screen into the HUD's batch, which the next frame builds anew, and reads it back: an input and the effect
    // on its right are one row.
    public static List<Control> DrawnControls(Stage stage)
    {
        Vector2i size = stage.Render.ViewportSize;
        UiLayout layout = UiLayout.Create(size.X, size.Y, stage.Settings.UiScaleSetting);
        UiBatch batch = stage.Hud;
        UiSpriteTable table = stage.Late.Get<Dream.Rendering.Ui.UiAtlasStore>(stage.Render, "_uiAtlas").Table!;
        UiInputRouter router = new();
        MenuWidgets widgets = new();
        batch.BeginFrame(in layout);
        router.BeginFrame(new UiPointer(new Vector2(-1f, -1f), false, false, true));
        widgets.Begin(batch, router, MenuSkin.From(table), in layout);
        stage.Late.Call(typeof(KeyBindingsPanel), "Build", widgets, false, stage.Late.Make(typeof(CameraBindingEditor)));
        router.EndFrame();
        IReadOnlyList<HudReader.Line> lines = new HudReader(stage.Late, batch, table).Lines();
        stage.Step();
        return [.. lines.SelectMany(input => lines
            .Where(effect => effect.Rect.X > input.Rect.Right
                && Math.Abs(WindowMeasures.Centre(effect.Rect).Y - WindowMeasures.Centre(input.Rect).Y) < input.Rect.H * 0.5f)
            .OrderBy(effect => effect.Rect.X)
            .Take(1)
            .Select(effect => new Control(input.Text, effect.Text)))];
    }

    // How the game writes a key.
    public static string NameOf(Late late, Keys key) =>
        (string)late.Get(late.Call(typeof(CameraBinding), "Of", key)!, "DisplayName")!;

    private void Press(params Keys[] keys)
    {
        stage.Press(1, keys);
        stage.Step(2);
    }

    // The keys that opened the window close it again, or else Esc does, which is all that is promised.
    private void Shut(params Keys[] keys)
    {
        Press(keys);
        if (Shown())
        {
            Press(Keys.Escape);
        }
    }

    private bool Opens(Keys[] keys)
    {
        Press(keys);
        return Shown() && Named() >= NamedWhenOpen;
    }

    // Reading words takes long; how much is drawn tells whether the window is still there.
    private bool Shown() => stage.Hud.QuadCount >= _quadsWhenShut + QuadsOfAWindow;

    private int Named()
    {
        IReadOnlyList<HudReader.Line> lines = stage.ReadHud().Lines();
        return Skills.Count(skill => WindowMeasures.NameLine(lines, skill.DisplayName) != null);
    }

    private void MoveTo(Vector2 at, params MouseButton[] down) => stage.Point(at.X, at.Y, down);
}
