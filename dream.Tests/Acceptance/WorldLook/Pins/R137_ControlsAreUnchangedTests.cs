using System.Reflection;
using Dream.Client.CameraControl;
using Dream.Client.Input;
using Dream.Client.Replication;
using Dream.Multiplayer.Sessions;
using Dream.Simulation.Combat;
using Dream.Simulation.Players;
using OpenTK.Mathematics;
using OpenTK.Windowing.GraphicsLibraryFramework;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Pins;

[Collection(Dream.Tests.RenderThreadAffinityCollection.Name)]
public sealed class R137_ControlsAreUnchangedTests
{
    // Every line is what the base 7257adee gives: the two tables of the key bindings panel, the default camera
    // bindings and the inputs the game reserves, and the command each single held key puts into a frame. The
    // table says "Left click: Move / attack"; what a click does at the base is pinned apart, below.
    private static readonly string[] BindingsAtTheBase =
    [
        "Entries Left click: Move / attack",
        "Entries Right click: Combat / build",
        "Entries Space: Jump",
        "Entries Shift: Sprint",
        "Entries Z: Walk",
        "Entries Q / R: Health / mana potion",
        "Entries E: Interact / pick up",
        "Entries 1 - 6: Quickbar",
        "Entries B / G: Build / combat mode",
        "Entries V: Inventory and character",
        "Entries Enter: Chat",
        "Entries Tab: Who is online",
        "Entries Esc: Menu",
        "Entries F3: Admin HUD (when enabled)",
        "CameraEntries Arrows / edge: Pan camera",
        "CameraEntries Mouse wheel: Zoom",
        "CameraEntries Home: Recentre camera",
        "CameraEntries Y: Free / follow camera",
        "default RotateLeft: key Comma",
        "default RotateRight: key Period",
        "default RotateDrag: mouse Button3",
        "reserved Space: Jump",
        "reserved D0: the number keys",
        "reserved D1: Quickbar",
        "reserved D2: Quickbar",
        "reserved D3: Quickbar",
        "reserved D4: Quickbar",
        "reserved D5: Quickbar",
        "reserved D6: Quickbar",
        "reserved D7: the number keys",
        "reserved D8: the number keys",
        "reserved D9: the number keys",
        "reserved A: Movement",
        "reserved B: Build mode",
        "reserved D: Movement",
        "reserved E: Interact / pick up",
        "reserved F: Freeze",
        "reserved G: Combat mode",
        "reserved Q: Health potion",
        "reserved R: Mana potion",
        "reserved S: Movement",
        "reserved V: Inventory and character",
        "reserved W: Movement",
        "reserved Y: Free / follow camera",
        "reserved Z: Walk",
        "reserved Escape: Menu",
        "reserved Enter: Chat",
        "reserved Tab: Who is online",
        "reserved Right: Pan camera",
        "reserved Left: Pan camera",
        "reserved Down: Pan camera",
        "reserved Up: Pan camera",
        "reserved Home: Recentre camera",
        "reserved PrintScreen: the system",
        "reserved F3: Admin HUD",
        "reserved F11: Fullscreen",
        "reserved KeyPadEnter: Chat",
        "reserved LeftShift: Sprint",
        "reserved LeftControl: Move down and shortcuts",
        "reserved LeftAlt: Alt + Enter (fullscreen)",
        "reserved LeftSuper: the system",
        "reserved RightShift: Sprint",
        "reserved RightControl: Move down and shortcuts",
        "reserved RightAlt: Alt + Enter (fullscreen)",
        "reserved RightSuper: the system",
        "reserved Menu: the system",
        "reserved mouse Button1: Move / attack",
        "reserved mouse Button2: Combat / build",
        "held Space: MoveIntent PlayerMoveIntent { ForwardAxis = 0, StrafeAxis = 0, VerticalAxis = 1, JumpPressed = True, FreezePressed = False, ToggleNoclipPressed = False, SprintHeld = False }",
        "held D0: MoveIntent PlayerMoveIntent { ForwardAxis = 0, StrafeAxis = 0, VerticalAxis = 0, JumpPressed = False, FreezePressed = False, ToggleNoclipPressed = True, SprintHeld = False }",
        "held A: steers -1 0",
        "held B: RequestedMode PlayerModeSwitchIntent { Mode = Building }",
        "held D: steers 1 0",
        "held F: MoveIntent PlayerMoveIntent { ForwardAxis = 0, StrafeAxis = 0, VerticalAxis = 0, JumpPressed = False, FreezePressed = True, ToggleNoclipPressed = False, SprintHeld = False }",
        "held G: RequestedMode PlayerModeSwitchIntent { Mode = Combat }",
        "held S: steers 0 -1",
        "held W: steers 0 1",
        "held LeftShift: MoveIntent PlayerMoveIntent { ForwardAxis = 0, StrafeAxis = 0, VerticalAxis = 0, JumpPressed = False, FreezePressed = False, ToggleNoclipPressed = False, SprintHeld = True }",
        "held LeftControl: MoveIntent PlayerMoveIntent { ForwardAxis = 0, StrafeAxis = 0, VerticalAxis = -1, JumpPressed = False, FreezePressed = False, ToggleNoclipPressed = False, SprintHeld = False }"
    ];

    // What a click does at the base, seen on the real scene. The bar is the base, not the wording of the table.
    private static readonly string[] ClicksAtTheBase =
    [
        "right click on the ground: walks there",
        "left click on the ground: nothing",
        "right click on an enemy: attacks it",
        "left click on the name of an item on the ground: takes it"
    ];

    [WorldLookFact("R137")]
    public void KeyAndMouseBindingsEqualTheBase() => Same(BindingsAtTheBase, Bindings());

    [WorldLookFact("R137")]
    public void AClickOnGroundEnemyAndItemMeansWhatItMeansAtTheBase()
    {
        Stage.Run("R137", stage =>
        {
            List<string> measured = [];
            const string Item = "HealthPotion";
            stage.Point(480, 320);
            stage.Step(10);

            // The pointer goes to a pixel first, as the scene reads it from the frame before; then one press and release.
            void Click(Vector2 at, MouseButton button)
            {
                stage.Point(at.X, at.Y);
                stage.Step(2);
                stage.Point(at.X, at.Y, button);
                stage.Step(3);
                stage.Point(at.X, at.Y);
            }

            // Steps until it has happened, or until the frames are used up.
            void Wait(int frames, Func<bool>? done = null)
            {
                for (int i = 0; i < frames && done?.Invoke() != true; i++)
                {
                    stage.Step();
                    Thread.Sleep(1);
                }
            }

            // Until the player has stood on one spot for half a second, so that no walk runs on into the next click.
            void Rest()
            {
                Vector3 last = stage.Player;
                int still = 0;
                Wait(600, () =>
                {
                    still = (stage.Player - last).Length < 0.001f ? still + 1 : 0;
                    last = stage.Player;
                    return still >= 30;
                });
            }

            foreach (MouseButton button in new[] { MouseButton.Right, MouseButton.Left })
            {
                Vector3 from = stage.Player;
                Vector3 goal = from + (button == MouseButton.Right ? new Vector3(-4f, 0f, 0f) : new Vector3(4f, 0f, 0f));
                Click(stage.ToPixel(goal), button);
                Rest();
                measured.Add($"{Name(button)} click on the ground: {Walk(from, goal, stage.Player)}");
            }

            // A wolf alone, so that the one clicked is the one that was spawned.
            int hits = 0;
            stage.Dev("clear");
            stage.Dev("spawn wolf 1 4");
            stage.Step(5);
            var wolf = stage.World.Enemies.ActiveActors.MinBy(e => (e.Position - stage.Player).Length);
            Assert.True(wolf != null, "R137: looked for a wolf to click, found none");
            stage.ServerEvents.Subscribe<DamageAppliedEvent>(damage => hits += damage.Actor.Id == wolf!.Combatant.Actor.Id ? 1 : 0);
            Click(stage.ToPixel(wolf!.Position + new Vector3(0f, 0.5f, 0f)), MouseButton.Right);
            Wait(600, () => hits > 0);
            measured.Add($"right click on an enemy: {(hits > 0 ? "attacks it" : "no hit")}");

            stage.Dev("clear");
            Rest();
            ClientGroundItemCache items = stage.Late.Get<ClientGroundItemCache>(stage.Scene, "_groundItems");
            int before = items.Count;
            stage.Dev("drop potion.health");
            stage.StepUntil("the dropped potion on the ground", () => items.Count > before);
            Wait(30);
            long dropped = items[items.Count - 1].ItemInstanceId;
            Vector2 at = stage.ToPixel(items[items.Count - 1].Position);
            // Its name stands over it: the nearest of the lines that say it.
            var names = stage.ReadHud().Lines().Where(l => l.Text.Contains(Item, StringComparison.Ordinal))
                .Select(l => new Vector2((l.Rect.X + l.Rect.Right) / 2f, (l.Rect.Y + l.Rect.Bottom) / 2f))
                .OrderBy(centre => (centre - at).Length).ToList();
            Assert.True(names.Count > 0, "R137: looked for the name of the dropped potion on the screen, found none");
            Click(names[0], MouseButton.Left);
            Wait(240, () => !items.TryGet(dropped, out _));
            measured.Add($"left click on the name of an item on the ground: {(items.TryGet(dropped, out _) ? "leaves it" : "takes it")}");

            Same(ClicksAtTheBase, measured);
        });
    }

    [WorldLookFact("R137")]
    public void TheMeasureRefusesAChangedBindingAndAChangedMeaningOfAClick()
    {
        Assert.Empty(Differences(BindingsAtTheBase, BindingsAtTheBase));
        Assert.Empty(Differences(ClicksAtTheBase, ClicksAtTheBase));
        Assert.Single(Differences(BindingsAtTheBase, BindingsAtTheBase.Skip(1).ToArray()));
        Assert.Single(Differences(ClicksAtTheBase, ClicksAtTheBase.Select(c => c.Replace("ground: nothing", "ground: walks there")).ToArray()));
        Assert.Equal("walks there", Walk(Vector3.Zero, new Vector3(4f, 0f, 0f), new Vector3(3.8f, 0f, 0f)));
        Assert.Equal("nothing", Walk(Vector3.Zero, new Vector3(4f, 0f, 0f), new Vector3(0.05f, 0f, 0f)));
        Assert.Equal("walks elsewhere", Walk(Vector3.Zero, new Vector3(4f, 0f, 0f), new Vector3(-3f, 0f, 0f)));
    }

    private static string Name(MouseButton button) => button == MouseButton.Right ? "right" : "left";

    // Within a metre of the clicked place counts as walking there; under a quarter of a metre as standing still.
    private static string Walk(Vector3 from, Vector3 goal, Vector3 now)
    {
        static float Flat(Vector3 a, Vector3 b) => new Vector2(a.X - b.X, a.Z - b.Z).Length;
        return Flat(from, now) < 0.25f ? "nothing" : Flat(goal, now) < 1f ? "walks there" : "walks elsewhere";
    }

    private static void Same(string[] pinned, IReadOnlyList<string> measured)
    {
        List<string> differences = Differences(pinned, measured);
        Assert.True(differences.Count == 0, $"R137: looked for the controls of the base, found {differences.Count} not met: {string.Join("; ", differences)}");
    }

    private static List<string> Differences(string[] pinned, IReadOnlyList<string> measured) =>
    [
        .. pinned.Except(measured).Select(want =>
        {
            string name = want[..(want.IndexOf(": ", StringComparison.Ordinal) + 2)];
            return $"wanted \"{want}\", measured {string.Join(" and ", measured.Where(m => m.StartsWith(name, StringComparison.Ordinal)).Except(pinned).DefaultIfEmpty("nothing"))}";
        })
    ];

    internal static List<string> Bindings()
    {
        List<string> lines = [];
        Type? panel = Late.Find("KeyBindingsPanel");
        Assert.True(panel != null, "R137: looked for KeyBindingsPanel, found no such type");
        foreach (string table in new[] { "Entries", "CameraEntries" })
        {
            var entries = panel!.GetField(table, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(null) as (string Input, string Effect)[];
            Assert.True(entries != null, $"R137: looked for the table KeyBindingsPanel.{table}, found none");
            lines.AddRange(entries!.Select(e => $"{table} {e.Input}: {e.Effect}"));
        }

        lines.AddRange(Enum.GetValues<CameraBindingAction>().Select(action => $"default {action}: {Describe(CameraBinding.DefaultFor(action))}"));
        lines.AddRange(Enum.GetValues<Keys>().Distinct().Where(k => k != Keys.Unknown)
            .Select(k => (Key: k, Use: CameraBinding.ReservedFor(CameraBinding.Of(k))))
            .Where(k => k.Use != null)
            .Select(k => $"reserved {k.Key}: {k.Use}"));
        lines.AddRange(new[] { MouseButton.Left, MouseButton.Right }
            .Select(button => $"reserved mouse {button}: {CameraBinding.ReservedFor(CameraBinding.Of(button))}"));

        // The frame a single held key gives, and where it steers on the screen (x right, y up).
        PlayerSessionId session = new("keys");
        (PlayerCommandFrame Frame, Vector2 Axes) Held(Keys held)
        {
            PlayerCommandFrame frame = PlayerController.CaptureCommandFrame(session, 1, key => key == held, true, false, out Vector2 axes);
            return (QuickbarInput.RemapModeKeys(frame, held == Keys.B, held == Keys.G, true), axes);
        }

        PlayerCommandFrame idle = Held(Keys.Unknown).Frame;
        PropertyInfo[] parts = typeof(PlayerCommandFrame).GetProperties();
        foreach (Keys key in Enum.GetValues<Keys>().Distinct())
        {
            (PlayerCommandFrame held, Vector2 axes) = Held(key);
            List<string> changed =
            [
                .. parts.Where(p => !Equals(p.GetValue(held), p.GetValue(idle)))
                    .Select(p => FormattableString.Invariant($"{p.Name} {p.GetValue(held)}"))
            ];
            if (axes != Vector2.Zero)
            {
                changed.Add(FormattableString.Invariant($"steers {axes.X} {axes.Y}"));
            }

            if (changed.Count > 0)
            {
                lines.Add($"held {key}: {string.Join(", ", changed)}");
            }
        }

        return lines;
    }

    private static string Describe(CameraBinding binding) => binding.Mouse is { } button ? $"mouse {button}" : $"key {binding.Key}";
}
