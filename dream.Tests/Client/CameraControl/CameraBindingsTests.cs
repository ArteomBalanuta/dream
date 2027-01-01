using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using Dream.Application;
using Dream.Client.CameraControl;
using Dream.Client.Menu;
using Dream.Client.Scenes;
using Dream.Configuration;
using Dream.Rendering.Core;
using Dream.Rendering.Ui.Menu;
using Dream.Tests.Support;
using OpenTK.Mathematics;
using OpenTK.Windowing.GraphicsLibraryFramework;
using Xunit;

namespace Dream.Tests.Client.CameraControl;

public sealed class CameraBindingsTests
{
    private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    private static readonly Vector2i Size = new(1000, 600);
    private static readonly CameraGate Open = new(true, true, false, false, false);

    private static CameraBinding Key(Keys key) => CameraBinding.Of(key);

    private static CameraBinding Button(MouseButton button) => CameraBinding.Of(button);

    private sealed class Store
    {
        public TacticalCameraSettings Settings = TacticalCameraSettings.Default;
        public int Writes;

        public CameraBindingEditor Editor() => new(() => Settings, next =>
        {
            Settings = next;
            Writes++;
        });
    }

    [Fact]
    public void Defaults_AreTodaysControls()
    {
        TacticalCameraSettings settings = TacticalCameraSettings.Default;
        Assert.Equal(Key(Keys.Comma), settings.RotateLeftBinding);
        Assert.Equal(Key(Keys.Period), settings.RotateRightBinding);
        Assert.Equal(Button(MouseButton.Middle), settings.RotateDragBinding);
    }

    [Theory]
    [InlineData(CameraBindingAction.RotateLeft)]
    [InlineData(CameraBindingAction.RotateRight)]
    [InlineData(CameraBindingAction.RotateDrag)]
    public void Listening_TakesAKeyOrASideButton(CameraBindingAction action)
    {
        foreach (CameraBinding input in new[] { Key(Keys.T), Button(MouseButton.Button4), Button(MouseButton.Button5) })
        {
            Store store = new();
            CameraBindingEditor editor = store.Editor();
            editor.Begin(action);

            Assert.True(editor.Press(input));

            Assert.Null(editor.Listening);
            Assert.Null(editor.Message);
            Assert.Equal(input, store.Settings.Binding(action));
            Assert.Equal(1, store.Writes);
        }
    }

    [Fact]
    public void NotListening_APressIsLeftAlone()
    {
        Store store = new();
        CameraBindingEditor editor = store.Editor();

        Assert.False(editor.Press(Key(Keys.T)));
        Assert.False(editor.ClaimsKeyboard(anyKeyDown: true));
        Assert.Equal(0, store.Writes);
    }

    [Fact]
    public void Esc_CancelsAndBindsNothing()
    {
        Store store = new();
        CameraBindingEditor editor = store.Editor();
        editor.Begin(CameraBindingAction.RotateLeft);

        Assert.True(editor.Press(Key(Keys.Escape)));

        Assert.Null(editor.Listening);
        Assert.Null(editor.Message);
        Assert.Equal(0, store.Writes);
    }

    [Fact]
    public void LeavingTheScreen_EndsListening_AndShowingItDoesNot()
    {
        CameraBindingEditor editor = new();
        editor.Begin(CameraBindingAction.RotateLeft);
        editor.SyncScreen(showing: true);
        Assert.Equal(CameraBindingAction.RotateLeft, editor.Listening);

        editor.SyncScreen(showing: false);
        Assert.Null(editor.Listening);
        Assert.False(editor.Press(Key(Keys.T)));
    }

    public static TheoryData<Keys> GameKeys => new()
    {
        Keys.W, Keys.A, Keys.S, Keys.D, Keys.D0, Keys.D1, Keys.D2, Keys.D3, Keys.D4, Keys.D5, Keys.D6, Keys.D7, Keys.D8, Keys.D9,
        Keys.Space, Keys.LeftShift, Keys.RightShift, Keys.LeftControl, Keys.RightControl, Keys.LeftAlt, Keys.RightAlt,
        Keys.Enter, Keys.KeyPadEnter, Keys.Tab, Keys.F3, Keys.F11, Keys.F, Keys.Home, Keys.Y,
        Keys.Up, Keys.Down, Keys.Left, Keys.Right, Keys.B, Keys.G, Keys.Q, Keys.R, Keys.E, Keys.V, Keys.Z,
        Keys.LeftSuper, Keys.PrintScreen, Keys.Unknown
    };

    [Theory]
    [MemberData(nameof(GameKeys))]
    public void AKeyTheGameUses_IsRefusedWithAMessage_AndListeningGoesOn(Keys key)
    {
        Store store = new();
        CameraBindingEditor editor = store.Editor();
        editor.Begin(CameraBindingAction.RotateDrag);

        Assert.True(editor.Press(Key(key)));

        Assert.Equal(CameraBindingAction.RotateDrag, editor.Listening);
        Assert.False(string.IsNullOrWhiteSpace(editor.Message));
        Assert.Equal(0, store.Writes);
    }

    [Fact]
    public void K_Belongs_To_The_Skills_Window()
    {
        Store store = new();
        CameraBindingEditor editor = store.Editor();
        editor.Begin(CameraBindingAction.RotateLeft);

        editor.Press(Key(Keys.K));

        Assert.Equal("K is used by Skills.", editor.Message);
        Assert.Equal(0, store.Writes);

        // What a player chose before the window existed stays.
        Assert.True(Key(Keys.K).IsAllowed);
        Assert.Equal(Key(Keys.K), CameraBinding.Parse("k"));
        TacticalCameraSettings stored = TacticalCameraSettings.Default with { RotateLeftBinding = Key(Keys.K) };
        Assert.Equal(Key(Keys.K), stored.Sanitized().RotateLeftBinding);
        Assert.Equal(Key(Keys.K), Load("camera_key_rotate_left=k").RotateLeftBinding);
    }

    [Theory]
    [InlineData(MouseButton.Left, "Left mouse is used by Move / attack.")]
    [InlineData(MouseButton.Right, "Right mouse is used by Combat / build.")]
    public void LeftAndRightMouse_AreRefused(MouseButton button, string message)
    {
        Store store = new();
        CameraBindingEditor editor = store.Editor();
        editor.Begin(CameraBindingAction.RotateLeft);

        editor.Press(Button(button));

        Assert.Equal(message, editor.Message);
        Assert.Equal(0, store.Writes);
    }

    [Fact]
    public void AnInputAnotherCameraActionHas_IsRefusedAndNamed_ItsOwnIsAccepted()
    {
        Store store = new();
        CameraBindingEditor editor = store.Editor();
        editor.Begin(CameraBindingAction.RotateLeft);

        editor.Press(Button(MouseButton.Middle));
        Assert.Equal("Middle mouse is used by Rotate camera (hold + drag).", editor.Message);
        editor.Press(Key(Keys.Period));
        Assert.Equal("Period (.) is used by Rotate camera right.", editor.Message);
        Assert.Equal(0, store.Writes);

        editor.Press(Key(Keys.Comma));
        Assert.Null(editor.Listening);
        Assert.Equal(Key(Keys.Comma), store.Settings.RotateLeftBinding);
    }

    [Fact]
    public void Reset_RestoresTheThreeDefaults_AndNothingElse()
    {
        Store store = new()
        {
            Settings = TacticalCameraSettings.Default with
            {
                PanSpeed = 22f,
                RotateLeftBinding = Key(Keys.T),
                RotateRightBinding = Key(Keys.U),
                RotateDragBinding = Button(MouseButton.Button4)
            }
        };
        CameraBindingEditor editor = store.Editor();
        editor.Begin(CameraBindingAction.RotateLeft);

        editor.ResetToDefaults();

        Assert.Null(editor.Listening);
        Assert.Equal(TacticalCameraSettings.Default with { PanSpeed = 22f }, store.Settings);
    }

    [Fact]
    public void ACapturedPress_IsClaimedUntilEveryKeyIsUp()
    {
        CameraBindingEditor editor = new();
        editor.Begin(CameraBindingAction.RotateLeft);
        Assert.True(editor.ClaimsKeyboard(anyKeyDown: false));

        editor.Press(Key(Keys.Escape));

        Assert.True(editor.ClaimsKeyboard(anyKeyDown: true));
        Assert.True(editor.ClaimsKeyboard(anyKeyDown: true));
        Assert.False(editor.ClaimsKeyboard(anyKeyDown: false));
        Assert.False(editor.ClaimsKeyboard(anyKeyDown: true));
    }

    // The pause menu: PlayScene polls Esc itself, so the Esc that cancelled must not also step back.
    [Fact]
    public void PauseMenu_TheEscThatCancelsListening_DoesNotStepBackOrClose()
    {
        PlayScene scene = (PlayScene)RuntimeHelpers.GetUninitializedObject(typeof(PlayScene));
        GameSettings settings = new(new Vector2i(1280, 720));
        settings.ToggleSettings();
        Set(scene, "_settings", settings);
        Set(scene, "_loadingGate", new LoadingGate(LoadingGateMode.Off));
        int stepsBack = 0;
        scene.TryEscapeBack = () =>
        {
            stepsBack++;
            return true;
        };
        CameraBindingEditor editor = new();
        scene.MenuClaimsKeyboard = editor.ClaimsKeyboard;
        MethodInfo globalInput = typeof(PlayScene).GetMethod("HandleGlobalInput", Fields)!;
        void Frame(params Keys[] down) => globalInput.Invoke(scene, [TestKeyboard.Down(down)]);

        editor.Begin(CameraBindingAction.RotateLeft);
        Frame();
        editor.Press(Key(Keys.Escape));
        Frame(Keys.Escape);
        Frame(Keys.Escape);
        Frame();

        Assert.Equal(0, stepsBack);
        Assert.True(settings.PauseMenuVisible);

        Frame(Keys.Escape);
        Assert.Equal(1, stepsBack);
    }

    private static void Set(object target, string field, object value) =>
        typeof(PlayScene).GetField(field, Fields)!.SetValue(target, value);

    [Fact]
    public void Config_RoundTripsTheBindingsAndKeepsReadableNames()
    {
        string path = Path.Combine(Path.GetTempPath(), $"dream-binds-{Guid.NewGuid():N}.txt");
        try
        {
            DesktopClientConfig config = new()
            {
                TacticalCamera = TacticalCameraSettings.Default with
                {
                    RotateLeftBinding = Key(Keys.LeftBracket),
                    RotateRightBinding = Button(MouseButton.Button5),
                    RotateDragBinding = Key(Keys.T)
                }
            };
            DesktopClientTextConfig.Save(path, config);
            string text = File.ReadAllText(path);
            Assert.Contains("camera_key_rotate_left=leftbracket", text);
            Assert.Contains("camera_key_rotate_right=mouse5", text);
            Assert.Contains("camera_key_rotate_drag=t", text);

            TacticalCameraSettings loaded = DesktopClientTextConfig.LoadOrCreate(path).TacticalCamera;
            Assert.Equal(config.TacticalCamera.Sanitized(), loaded);

            GameSettings settings = new(new Vector2i(1280, 720));
            settings.SetTacticalCamera(loaded);
            Assert.Equal(loaded, new CameraInputSampler(settings.TacticalCamera).Settings);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData("", "")]
    [InlineData("nonsense", "nonsense")]
    [InlineData("44", "46")]
    [InlineData("t,u", "u,t")]
    [InlineData("w", "mouse_left")]
    [InlineData("escape", "f11")]
    [InlineData("t", "t")]
    public void Config_BadValuesFallBackToTheDefaults(string left, string right)
    {
        TacticalCameraSettings loaded = Load(
            $"camera_key_rotate_left={left}",
            $"camera_key_rotate_right={right}",
            "camera_key_rotate_drag=mouse9");

        Assert.Equal(TacticalCameraSettings.Default.Sanitized(), loaded);
    }

    [Fact]
    public void Config_OneBadOrMissingValueKeepsTheOthers_AndADuplicateDropsAllThree()
    {
        TacticalCameraSettings partly = Load("camera_key_rotate_left=T", "camera_key_rotate_right=bogus");
        Assert.Equal(Key(Keys.T), partly.RotateLeftBinding);
        Assert.Equal(Key(Keys.Period), partly.RotateRightBinding);
        Assert.Equal(Button(MouseButton.Middle), partly.RotateDragBinding);

        // The missing right key defaults to '.', which the left one claims.
        Assert.Equal(TacticalCameraSettings.Default.Sanitized(), Load("camera_key_rotate_left=period", "camera_key_rotate_drag=mouse4"));
    }

    private static TacticalCameraSettings Load(params string[] lines)
    {
        string path = Path.Combine(Path.GetTempPath(), $"dream-binds-{Guid.NewGuid():N}.txt");
        try
        {
            File.WriteAllLines(path, lines);
            return DesktopClientTextConfig.LoadOrCreate(path).TacticalCamera;
        }
        finally
        {
            File.Delete(path);
        }
    }

    // ---- sampler ----

    private static MouseState Mouse(float x, params MouseButton[] down)
    {
        MouseState state = (MouseState)Activator.CreateInstance(typeof(MouseState), nonPublic: true)!;
        typeof(MouseState).GetProperty("Position", Fields)!.SetValue(state, new Vector2(x, 300));
        PropertyInfo button = typeof(MouseState).GetProperties(Fields)
            .Single(p => p.GetIndexParameters() is [{ ParameterType: var t }] && t == typeof(MouseButton));
        foreach (MouseButton pressed in down)
        {
            button.SetValue(state, true, [pressed]);
        }

        return state;
    }

    private static CameraInputSampler Sampler(TacticalCameraSettings settings)
    {
        CameraInputSampler sampler = new(settings);
        sampler.OnFocusChanged(true, 0);
        sampler.OnCursorEnterLeave(true, 0);
        return sampler;
    }

    private static void Collect(CameraInputSampler sampler, MouseState mouse, Keys[] keys, CameraGate? gate = null, bool overHud = false) =>
        sampler.Collect(mouse, TestKeyboard.Down(keys), Size, 1f, new WorldPointerState(new Vector2(500, 300), false, false, overHud), gate ?? Open, 10);

    private static TacticalCameraSettings Rebound(CameraBinding left, CameraBinding right, CameraBinding drag) =>
        TacticalCameraSettings.Default with { RotateLeftBinding = left, RotateRightBinding = right, RotateDragBinding = drag };

    [Fact]
    public void Sampler_ReboundKeyAndButtonStep_AndTheOldKeysDoNothing()
    {
        CameraInputSampler s = Sampler(Rebound(Key(Keys.T), Button(MouseButton.Button5), Button(MouseButton.Button4)));

        Collect(s, Mouse(0, MouseButton.Middle), [Keys.Comma, Keys.Period]);
        CameraInputFrame old = s.Take();
        Assert.Equal(0, old.RotateSteps);
        Assert.False(old.RotateDragActive);

        Collect(s, Mouse(0), [Keys.T]);
        Collect(s, Mouse(0), [Keys.T]);
        Assert.Equal(-1, s.Take().RotateSteps);
        Collect(s, Mouse(0, MouseButton.Button5), []);
        Collect(s, Mouse(0, MouseButton.Button5), []);
        Assert.Equal(1, s.Take().RotateSteps);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Sampler_ReboundDrag_HoldsAndReleasesLikeTheMiddleButton(bool onKey)
    {
        CameraBinding drag = onKey ? Key(Keys.T) : Button(MouseButton.Button4);
        CameraInputSampler s = Sampler(Rebound(Key(Keys.Comma), Key(Keys.Period), drag));
        Keys[] keys = onKey ? [Keys.T] : [];
        MouseButton[] buttons = onKey ? [] : [MouseButton.Button4];

        // Over the HUD it does not start, and sliding off while still held does not start it either.
        Collect(s, Mouse(100, buttons), keys, overHud: true);
        Collect(s, Mouse(120, buttons), keys);
        Assert.False(s.RotateDragHeld);
        Collect(s, Mouse(120), []);

        Collect(s, Mouse(100, buttons), keys);
        Collect(s, Mouse(130, buttons), keys);
        Assert.True(s.RotateDragHeld);
        CameraInputFrame held = s.Take();
        Assert.Equal(30f, held.RotateDragPixels);
        Assert.True(held.RotateDragActive);

        Collect(s, Mouse(130), []);
        Assert.False(s.RotateDragHeld);
        Assert.True(s.Take().RotateDragReleased);
    }

    [Fact]
    public void Sampler_AnOpenChatLine_TakesADragKeyButNotADragButton()
    {
        CameraGate typing = Open with { KeysOpen = false };
        CameraInputSampler key = Sampler(Rebound(Key(Keys.Comma), Key(Keys.Period), Key(Keys.T)));
        Collect(key, Mouse(0), [Keys.T], typing);
        Assert.False(key.RotateDragHeld);
        Collect(key, Mouse(0), [Keys.T]);
        Assert.False(key.RotateDragHeld);

        CameraInputSampler button = Sampler(TacticalCameraSettings.Default);
        Collect(button, Mouse(0, MouseButton.Middle), [], typing);
        Assert.True(button.RotateDragHeld);
    }

    [Fact]
    public void Sampler_ABindingChange_AppliesLive()
    {
        CameraInputSampler s = Sampler(TacticalCameraSettings.Default);
        s.Settings = Rebound(Key(Keys.T), Key(Keys.U), Button(MouseButton.Middle));

        Collect(s, Mouse(0), [Keys.U]);

        Assert.Equal(1, s.Take().RotateSteps);
    }

    // ---- title menu ----

    [Fact]
    public void TitleMenu_EscCancelsListeningFirst_ThenLeavesTheScreen()
    {
        CameraBindingEditor editor = new();
        MainMenuScene scene = TitleOnKeyBindings(editor);
        editor.Begin(CameraBindingAction.RotateLeft);

        scene.HandleKey(MenuKey.Escape);
        Assert.Null(editor.Listening);
        Assert.Equal(MenuScreen.KeyBindings, scene.Screen);

        scene.HandleKey(MenuKey.Escape);
        Assert.Equal(MenuScreen.Options, scene.Screen);
    }

    [Fact]
    public void TitleMenu_LeavingTheScreenEndsListening()
    {
        CameraBindingEditor editor = new();
        MainMenuScene scene = TitleOnKeyBindings(editor);
        editor.Begin(CameraBindingAction.RotateLeft);

        scene.Handle(MenuAction.Back);

        Assert.Equal(MenuScreen.Options, scene.Screen);
        Assert.Null(editor.Listening);
    }

    private static MainMenuScene TitleOnKeyBindings(CameraBindingEditor editor)
    {
        MainMenuScene scene = new(
            (SinglePlayerLauncher)RuntimeHelpers.GetUninitializedObject(typeof(SinglePlayerLauncher)),
            [],
            keyBindings: editor);
        MenuScreenState screen = (MenuScreenState)typeof(MainMenuScene).GetField("_screen", Fields)!.GetValue(scene)!;
        screen.Apply(MenuAction.Options);
        screen.Apply(MenuAction.KeyBindings);
        return scene;
    }
}
