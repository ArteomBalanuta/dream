using System.Runtime.CompilerServices;
using OpenTK.Mathematics;
using OpenTK.Windowing.GraphicsLibraryFramework;
using Xunit;
using Dream.Application;
using Dream.Client.CameraControl;
using Dream.Client.Input;
using Dream.Multiplayer.Sessions;
using Dream.Rendering.Core;
using Dream.Simulation.Players;
using Dream.Tests.Support;

namespace Dream.Tests.Acceptance.Motion.Rules;

/// <summary>
/// R008: the controls stay as they are. The default bindings and the commands they give equal those of commit
/// <c>1fbfac0d</c>, with K added, which opens the skills window since. Every key is tried, so a key that gains a
/// command is as red as one that loses it. The keys the scene reads by itself (Q, R, E, V, Z, K, Tab, Escape, F3, the
/// mouse buttons) are held by the game's own table of taken keys; what the scene then does with them needs its window.
/// </summary>
public sealed class ControlRulesTests
{
    // What a press of one key asks of the simulation, through the movement reader and then the quickbar's, in the
    // order the scene applies them. Keys not listed ask nothing.
    private static readonly Dictionary<Keys, string> Commands = new()
    {
        [Keys.W] = "axes 0,1",
        [Keys.S] = "axes 0,-1",
        [Keys.A] = "axes -1,0",
        [Keys.D] = "axes 1,0",
        [Keys.Space] = "up 1; jump",
        [Keys.LeftControl] = "up -1",
        [Keys.LeftShift] = "sprint",
        [Keys.F] = "freeze",
        [Keys.D0] = "noclip",
        [Keys.B] = "mode Building",
        [Keys.G] = "mode Combat",
    };

    // The keys the game already reads, with what they do; a camera action may take none of them.
    private static readonly Dictionary<Keys, string> Taken = new()
    {
        [Keys.W] = "Movement", [Keys.A] = "Movement", [Keys.S] = "Movement", [Keys.D] = "Movement",
        [Keys.D1] = "Quickbar", [Keys.D2] = "Quickbar", [Keys.D3] = "Quickbar",
        [Keys.D4] = "Quickbar", [Keys.D5] = "Quickbar", [Keys.D6] = "Quickbar",
        [Keys.D0] = "the number keys", [Keys.D7] = "the number keys",
        [Keys.D8] = "the number keys", [Keys.D9] = "the number keys",
        [Keys.Space] = "Jump",
        [Keys.LeftShift] = "Sprint", [Keys.RightShift] = "Sprint",
        [Keys.LeftControl] = "Move down and shortcuts", [Keys.RightControl] = "Move down and shortcuts",
        [Keys.LeftAlt] = "Alt + Enter (fullscreen)", [Keys.RightAlt] = "Alt + Enter (fullscreen)",
        [Keys.Enter] = "Chat", [Keys.KeyPadEnter] = "Chat",
        [Keys.Tab] = "Who is online",
        [Keys.Escape] = "Menu",
        [Keys.F3] = "Admin HUD",
        [Keys.F11] = "Fullscreen",
        [Keys.F] = "Freeze",
        [Keys.Home] = "Recentre camera",
        [Keys.Y] = "Free / follow camera",
        [Keys.Up] = "Pan camera", [Keys.Down] = "Pan camera", [Keys.Left] = "Pan camera", [Keys.Right] = "Pan camera",
        [Keys.B] = "Build mode",
        [Keys.G] = "Combat mode",
        [Keys.Q] = "Health potion",
        [Keys.R] = "Mana potion",
        [Keys.E] = "Interact / pick up",
        [Keys.V] = "Inventory and character",
        [Keys.Z] = "Walk",
        [Keys.K] = "Skills",
        [Keys.LeftSuper] = "the system", [Keys.RightSuper] = "the system",
        [Keys.Menu] = "the system", [Keys.PrintScreen] = "the system",
    };

    private static IEnumerable<Keys> EveryKey() => Enum.GetValues<Keys>().Where(key => key != Keys.Unknown).Distinct();

    [AcceptanceFact("R008")]
    public void R008_EachKeyGivesTheSameCommand()
    {
        Assert.All(EveryKey(), key => Assert.Equal(
            (key, Commands.GetValueOrDefault(key, string.Empty)),
            (key, Command(TestKeyboard.Down(key)))));
        Assert.Equal(string.Empty, Command(TestKeyboard.Down()));
    }

    [AcceptanceFact("R008")]
    public void R008_TheAttackButtonIsCarriedInTheCommand()
    {
        PlayerCommandFrame frame = PlayerController.CaptureCommandFrame(
            new PlayerSessionId("s"), 1, _ => false, allowGameplayInput: true, primaryUsePressed: true, out _);

        Assert.True(frame.PrimaryUsePressed);
    }

    [AcceptanceFact("R008")]
    public void R008_TheKeysOneToSixPressTheQuickbar()
    {
        Keys[] slots = [Keys.D1, Keys.D2, Keys.D3, Keys.D4, Keys.D5, Keys.D6];

        Assert.All(EveryKey(), key =>
        {
            int slot = Array.IndexOf(slots, key);
            Assert.Equal((key, slot < 0 ? 0 : 1 << slot), (key, QuickbarInput.ReadMask(TestKeyboard.Down(key))));
        });
    }

    [AcceptanceFact("R008")]
    public void R008_TheTakenKeysAndButtonsAreTheSame()
    {
        Assert.All(EveryKey(), key => Assert.Equal(
            (key, Taken.GetValueOrDefault(key)),
            (key, CameraBinding.ReservedFor(CameraBinding.Of(key)))));
        Assert.Equal("Move / attack", CameraBinding.ReservedFor(CameraBinding.Of(MouseButton.Left)));
        Assert.Equal("Combat / build", CameraBinding.ReservedFor(CameraBinding.Of(MouseButton.Right)));
        Assert.Null(CameraBinding.ReservedFor(CameraBinding.Of(MouseButton.Middle)));
    }

    [AcceptanceFact("R008")]
    public void R008_TheDefaultCameraBindingsAreTheSame()
    {
        TacticalCameraSettings settings = TacticalCameraSettings.Default;

        Assert.Equal(CameraBinding.Of(Keys.Comma), CameraBinding.DefaultFor(CameraBindingAction.RotateLeft));
        Assert.Equal(CameraBinding.Of(Keys.Period), CameraBinding.DefaultFor(CameraBindingAction.RotateRight));
        Assert.Equal(CameraBinding.Of(MouseButton.Middle), CameraBinding.DefaultFor(CameraBindingAction.RotateDrag));
        Assert.Equal(CameraBinding.Of(Keys.Comma), settings.RotateLeftBinding);
        Assert.Equal(CameraBinding.Of(Keys.Period), settings.RotateRightBinding);
        Assert.Equal(CameraBinding.Of(MouseButton.Middle), settings.RotateDragBinding);
    }

    [AcceptanceTheory("R008")]
    [InlineData(Keys.Up, "pan 0,1")]
    [InlineData(Keys.Down, "pan 0,-1")]
    [InlineData(Keys.Left, "pan -1,0")]
    [InlineData(Keys.Right, "pan 1,0")]
    [InlineData(Keys.Comma, "rotate -1")]
    [InlineData(Keys.Period, "rotate 1")]
    [InlineData(Keys.Home, "recentre")]
    [InlineData(Keys.Y, "free or follow")]
    public void R008_ACameraKeyMovesTheCameraAsBefore(Keys key, string expected)
    {
        // The default drag is a mouse button, and the empty mouse state below cannot be asked for buttons, so this case
        // binds the drag to an unused key.
        CameraInputSampler sampler = new(TacticalCameraSettings.Default with { RotateDragBinding = CameraBinding.Of(Keys.F24) });
        sampler.OnFocusChanged(true, 0);
        MouseState mouse = (MouseState)RuntimeHelpers.GetUninitializedObject(typeof(MouseState));
        WorldPointerState pointer = default;

        sampler.Collect(mouse, TestKeyboard.Down(key), new Vector2i(1440, 1024), 1f, in pointer, new CameraGate { Open = true, KeysOpen = true }, 1);
        CameraInputFrame frame = sampler.Take();

        List<string> asked = [];
        if (frame.KeyPan != Vector2.Zero) asked.Add($"pan {frame.KeyPan.X},{frame.KeyPan.Y}");
        if (frame.RotateSteps != 0) asked.Add($"rotate {frame.RotateSteps}");
        if (frame.RecentrePressed) asked.Add("recentre");
        if (frame.ToggleAnchorPressed) asked.Add("free or follow");
        Assert.Equal(expected, string.Join("; ", asked));
    }

    [AcceptanceFact("R008")]
    public void R008_F11AndAltEnterSwitchTheWindowMode()
    {
        Assert.All(EveryKey(), key =>
        {
            bool enter = key is Keys.Enter or Keys.KeyPadEnter;
            Assert.Equal((key, key == Keys.F11), (key, WindowModeController.IsWindowModeToggle(key, 0, isRepeat: false)));
            Assert.Equal((key, key == Keys.F11 || enter), (key, WindowModeController.IsWindowModeToggle(key, KeyModifiers.Alt, isRepeat: false)));
        });
    }

    private static string Command(KeyboardState keys)
    {
        PlayerCommandFrame frame = PlayerController.CaptureCommandFrame(
            new PlayerSessionId("s"), 1, keys.IsKeyDown, allowGameplayInput: true, primaryUsePressed: false, out Vector2 axes);
        frame = QuickbarInput.RemapModeKeys(frame, keys, allowGameplayInput: true);
        PlayerMoveIntent move = frame.MoveIntent;

        List<string> asked = [];
        if (axes != Vector2.Zero) asked.Add($"axes {axes.X},{axes.Y}");
        if (move.ForwardAxis != 0f || move.StrafeAxis != 0f) asked.Add("facing axes");
        if (move.VerticalAxis != 0f) asked.Add($"up {move.VerticalAxis}");
        if (move.JumpPressed) asked.Add("jump");
        if (move.SprintHeld) asked.Add("sprint");
        if (move.FreezePressed) asked.Add("freeze");
        if (move.ToggleNoclipPressed) asked.Add("noclip");
        if (frame.RequestedMode.Mode is { } mode) asked.Add($"mode {mode}");
        if (frame.PrimaryUsePressed) asked.Add("use");
        if (frame.LookIntent != PlayerLookIntent.None) asked.Add("look");
        return string.Join("; ", asked);
    }
}
