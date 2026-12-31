using System.Reflection;
using Dream.Application;
using Dream.Client.Audio;
using Dream.Client.Networking;
using Dream.Client.Scenes;
using Dream.Configuration;
using Dream.Multiplayer.Sessions;
using Dream.Rendering.Core;
using Dream.Rendering.Effects;
using Dream.Rendering.Lighting;
using Dream.Rendering.Post;
using Dream.Rendering.Ui;
using Dream.Multiplayer.Protocol;
using Dream.Server;
using Dream.Simulation.Inventory;
using Dream.Simulation.Runtime;
using Dream.Tests.Integration;
using Dream.Tests.Support;
using Dream.Tests.Utilities;
using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;
using OpenTK.Windowing.Common;
using OpenTK.Windowing.GraphicsLibraryFramework;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills.Support.Files;

// The real game scene without its window: a PlayScene in the hidden context, joined to a server in this process. It is
// stepped by hand, so nothing waits for a clock, and it makes no sound: what it would play is written to Sounds.
// The test class belongs in RenderThreadAffinityCollection.
internal sealed class Stage
{
    private const int ReadyFrames = 900;

    private readonly PlayerSessionId _session;
    private readonly DelayLine? _line;

    private Stage(string id, Arena arena, PlayerSessionId session, PlayScene scene, GameSettings settings, DelayLine? line)
    {
        Arena = arena;
        _session = session;
        _line = line;
        Scene = scene;
        Settings = settings;
        Late = new Late(id, scene, settings);
        Render = Late.Get<Render>(scene, "_render");
        Late = Late.With(Render);
    }

    // The server behind the scene, where other players join: what they do is what this scene shows of a second client.
    public Arena Arena { get; }

    public PlayScene Scene { get; }

    public GameSettings Settings { get; }

    public Render Render { get; }

    public Late Late { get; }

    public WorldSessionRuntime World => Arena.World;

    // What the client's scene hears, and what the server's world says.
    public SceneEventHub Events => Late.Get<SceneEventHub>(Scene, "_events");

    public SceneEventHub ServerEvents => Arena.Events;

    // Every sound asked for, in order; At is null for one without a place.
    public List<(SoundId Id, Vector3? At, float Volume)> Sounds { get; } = [];

    public KeyboardState Keys { get; set; } = TestKeyboard.Down();

    public MouseState Mouse { get; } = (MouseState)Activator.CreateInstance(typeof(MouseState), nonPublic: true)!;

    public Vector3 Player => Late.Get<Dream.Client.World.ClientWorldSession>(Scene, "_runtime").Player.GetWorldPosition();

    public FrameLighting Lighting => Render.CurrentFrameLighting;

    public PointLight[] Lights => Render.Lights.Lights.ToArray();

    // The HUD as it was built for the last frame.
    public UiBatch Hud => Late.Get<UiBatch>(Render, "_uiBatch");

    public HudReader ReadHud() => new(Late, Hud, Late.Get<UiAtlasStore>(Render, "_uiAtlas").Table!);

    // The particles, halos and marks of the last frame.
    public FxInstance[] Effects
    {
        get
        {
            FxInstance[] all = new FxInstance[FxLimits.MaxInstances];
            int count = (int)Late.Call(Late.Get<FxSimulation>(Scene, "_fxSimulation"), "WriteInstances", all)!;
            return all[..count];
        }
    }

    // The body of the scene's own player as the server has it.
    public IAuthoritativePlayerTarget Body
    {
        get
        {
            Assert.True(World.TryGetSessionPlayerTarget(_session, out IAuthoritativePlayerTarget? body), $"{Late.Id}: the scene's player is not in the world");
            return body!;
        }
    }

    public ConnectedPlayer Seat
    {
        get
        {
            Assert.True(World.Sessions.TryGet(_session, out ConnectedPlayer? seat), $"{Late.Id}: the scene's player has no seat");
            return seat!;
        }
    }

    // samples: what the scene is drawn with; 0 as the hidden window has it. ticksEachWay: how long the scene's own line
    // holds what is sent, in both directions; other players have no delay. before: runs on the server before the scene
    // joins, so that the scene comes into something that is already going on.
    public static void Run(string id, Action<Stage> act, int width = 960, int height = 640, int samples = 0, int ticksEachWay = 0, bool pvp = false,
        Action<Arena>? before = null)
    {
        HiddenGlContext.Run(() =>
        {
            FieldInfo current = typeof(GameAudio).GetField("s_current", BindingFlags.Static | BindingFlags.NonPublic)!;
            object audioBefore = current.GetValue(null)!;
            Action<UiFeedback>? feedbackBefore = UiInputRouter.Feedback;
            Stage? stage = null;
            using Arena arena = new(id, pvp: pvp);
            using DelayLine? line = ticksEachWay > 0 ? new DelayLine(arena.Server.Port) : null;
            try
            {
                ResizeWindow(width, height);
                before?.Invoke(arena);
                current.SetValue(null, Ear.Listen((method, arguments) => stage?.Hear(method, arguments)));
                Task<ServerConnection> accept = arena.Server.Service.AcceptOnThreadPoolAsync();
                const string Name = "skill-stage";
                RemoteClientSession session = RemoteClientSession.ConnectAsync(
                    new RemoteClientOptions("127.0.0.1", line?.Port ?? arena.Server.Port, Name, Name, Name, TestAccountTokens.For(Name)),
                    timeProvider: SlowedTestClock.Instance).GetAwaiter().GetResult();
                accept.WaitAsync(WireLoopbackServer.Timeout).GetAwaiter().GetResult();
                DesktopClientConfig config = new() { AudioEnabled = false };
                GameSettings settings = (GameSettings)new Late(id, config).Make(typeof(GameSettings), new Vector2i(width, height));
                using PlayScene scene = (PlayScene)new Late(id, config).Make(typeof(PlayScene), settings, session);
                stage = new Stage(id, arena, new PlayerSessionId(Name), scene, settings, line);
                if (samples > 0)
                {
                    stage.Late.Set(scene, "_contextSamples", samples);
                }

                stage.WaitUntilReady();
                if (line != null)
                {
                    // Only now: the world comes over in many round trips.
                    line.TicksEachWay = ticksEachWay;
                    stage.Step(4 * ticksEachWay);
                }

                act(stage);
            }
            finally
            {
                current.SetValue(null, audioBefore);
                UiInputRouter.Feedback = feedbackBefore;
            }
        });
    }

    // One server tick, one update and one drawn frame at a time. A frame is as long as a tick unless told otherwise.
    public void Step(int frames = 1, double seconds = SimulationClock.FixedDeltaSeconds)
    {
        // A frame time of zero makes ImGui assert in a message box, and the run hangs.
        Assert.True(seconds > 0d, "Stage.Step needs a frame time above zero");
        FrameEventArgs args = new(seconds);
        for (int i = 0; i < frames; i++)
        {
            Arena.Step();
            _line?.Advance();
            Late.Call(Scene, "Update", args, Keys, Mouse);
            Late.Call(Scene, "Render", args, true, Mouse, (Action<Vector2i>)(_ => { }));
        }
    }

    // Puts a skill or an item on a slot (0 to 5) as the quickbar itself does, and waits until the bar shows it.
    public void Bind(int slot, string key, QuickbarEntryKind kind = QuickbarEntryKind.Skill)
    {
        Late.Call(Scene, "SendEconomyIntent", new QuickbarBindIntent(slot, kind, key));
        StepUntil($"{key} on slot {slot + 1}", () => Late.Get<Dream.Rendering.Hud.QuickbarHudState>(Scene, "_quickbarHud").Slot(slot).Key == key);
    }

    // Holds these keys down for some frames and lets them go; the last frame is one with every key up.
    public void Press(int frames, params Keys[] keys)
    {
        KeyboardState before = Keys;
        Keys = TestKeyboard.Down(keys);
        Step(frames);
        Keys = before;
        Step();
    }

    // Puts the scene's player there, on the server and in the scene, and lets both settle.
    public void Place(Vector3 at)
    {
        Body.SetWorldPosition(at);
        Late.Get<Dream.Client.World.ClientWorldSession>(Scene, "_runtime").Player.SetWorldPosition(at);
        Step(20);
    }

    // The same blocks in the server's world and in the scene's.
    public void Block(params Vector3[] cells)
    {
        Arena.Block(cells);
        foreach (Vector3 cell in cells)
        {
            Late.Get<Dream.Client.World.ClientWorldSession>(Scene, "_runtime").Map.AddCube(cell);
        }
    }

    // Full health and mana, and no cooldown.
    public void Refresh()
    {
        Body.Combatant.Health.SetAuthoritativeState(Body.Combatant.Health.MaxHealth, Body.Combatant.Health.MaxHealth);
        Body.Combatant.SetMana(Body.Combatant.MaxMana);
        Late.Call(Seat.Cooldowns, "Clear");
        Step(10);
    }

    // Steps until something has happened. Whatever goes through the server and back (a skill, an item, a chat line) arrives
    // over loopback in its own time, so a fixed number of frames is not enough for it. What is published on Events is seen
    // in the next frame: use that where a test counts frames.
    public void StepUntil(string what, Func<bool> done, int frames = 1500)
    {
        for (int i = 0; i < frames; i++)
        {
            if (done())
            {
                return;
            }

            Step();
            Thread.Sleep(1);
        }

        Assert.Fail($"{Late.Id}: {what} did not happen within {frames} frames");
    }

    // The pointer in pixels from the top left, and the buttons that are down from the next frame on.
    public void Point(float x, float y, params MouseButton[] down)
    {
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        typeof(MouseState).GetProperty(nameof(MouseState.Position), Any)!.SetValue(Mouse, new Vector2(x, y));
        PropertyInfo button = typeof(MouseState).GetProperties(Any)
            .Single(p => p.GetIndexParameters() is [{ ParameterType: var type }] && type == typeof(MouseButton));
        foreach (MouseButton one in Enum.GetValues<MouseButton>().Distinct())
        {
            button.SetValue(Mouse, down.Contains(one), [one]);
        }
    }

    // Shows this hour (0 to 24) from the next frame on; the world's own clock runs on.
    public void ShowHour(float hour)
    {
        Render.TimeOfDayOverride.Enabled = true;
        Render.TimeOfDayOverride.Hours = hour;
        Step(2);
    }

    // A staging command as the chat takes it after "/dev ": "spawn wolf 1 3", "tp 45 9", "give tool.torch", "clear", "hp 20".
    public void Dev(string line)
    {
        Assert.True(DevCommands.TryParse(line, out DevCommand command, out string error), $"{Late.Id}: {error}");
        (bool ok, string message) = command.Kind switch
        {
            DevCommandKind.Spawn => World.DevSpawn(_session, command.Key, command.Count, command.Distance),
            DevCommandKind.Teleport => World.DevTeleport(_session, command.Key, command.Key2, command.X, command.Z),
            DevCommandKind.Give => World.DevGive(_session, command.Key, command.Rarity, command.Count),
            DevCommandKind.Drop => World.DevDrop(_session, command.Key, command.Rarity, command.Count),
            DevCommandKind.Clear => World.DevClear(_session, command.Distance),
            DevCommandKind.Heal => World.DevHeal(_session),
            DevCommandKind.SetHealth => World.DevSetHealth(_session, command.Count),
            DevCommandKind.SetMana => World.DevSetMana(_session, command.Count),
            _ => (false, $"the stage has no {command.Kind}")
        };
        Assert.True(ok, $"{Late.Id}: {message}");
    }

    public void Resize(int width, int height)
    {
        ResizeWindow(width, height);
        Late.Call(Scene, "Resize", new Vector2i(width, height));
        Step(2);
    }

    // Where a point of the world is in the picture, from its top left corner.
    public Vector2 ToPixel(Vector3 point)
    {
        Vector4 clip = new Vector4(point, 1f) * Render.LastWorldCamera!.GetViewMatrix() * Render.ProjectionMatrix;
        Vector2i size = Render.ViewportSize;
        return new Vector2(((clip.X / clip.W * 0.5f) + 0.5f) * size.X, (0.5f - (clip.Y / clip.W * 0.5f)) * size.Y);
    }

    // The finished picture, HUD included, 0..1.
    public Shot Picture()
    {
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
        Vector2i size = Render.ViewportSize;
        float[] rgb = new float[size.X * size.Y * 3];
        GL.PixelStore(PixelStoreParameter.PackAlignment, 1);
        GL.ReadPixels(0, 0, size.X, size.Y, PixelFormat.Rgb, PixelType.Float, rgb);
        GL.PixelStore(PixelStoreParameter.PackAlignment, 4);
        return new Shot(size.X, size.Y, rgb);
    }

    // The world before the last picture step: no HUD, no upper limit.
    public Shot WorldPicture()
    {
        SceneTarget target = Late.Get<SceneTarget>(Scene, "_sceneTarget");
        float[] rgb = new float[target.Width * target.Height * 3];
        GL.PixelStore(PixelStoreParameter.PackAlignment, 1);
        GL.BindTexture(TextureTarget.Texture2D, target.ResolvedTexture);
        GL.GetTexImage(TextureTarget.Texture2D, 0, PixelFormat.Rgb, PixelType.Float, rgb);
        GL.BindTexture(TextureTarget.Texture2D, 0);
        GL.PixelStore(PixelStoreParameter.PackAlignment, 4);
        return new Shot(target.Width, target.Height, rgb);
    }

    private void Hear(MethodInfo method, object?[] arguments)
    {
        if (method.Name is nameof(IGameAudio.Play) or nameof(IGameAudio.PlayAt))
        {
            Sounds.Add((
                arguments.OfType<SoundId>().First(),
                arguments.OfType<Vector3>().Select(at => (Vector3?)at).FirstOrDefault(),
                arguments.OfType<float>().FirstOrDefault(1f)));
        }
    }

    private void WaitUntilReady()
    {
        for (int frame = 0; frame < ReadyFrames; frame++)
        {
            Step();
            if (frame > 10
                && ModelAssets.PendingCount == 0
                && Render.ClassicHudAtlasState == UiAtlasState.Ready
                && Late.Get<WorldReadiness>(Scene, "_readiness").Ready)
            {
                Step(5);
                Sounds.Clear();
                return;
            }

            // The models and the art are decoded on other threads.
            Thread.Sleep(1);
        }

        Assert.Fail($"{Late.Id}: the scene was not ready after {ReadyFrames} frames");
    }

    // The window stays hidden; only the size of what is drawn into changes. By reflection, as the call takes a pointer.
    private static void ResizeWindow(int width, int height)
    {
        object window = typeof(GLFW).GetMethod(nameof(GLFW.GetCurrentContext))!.Invoke(null, null)!;
        typeof(GLFW).GetMethod(nameof(GLFW.SetWindowSize))!.Invoke(null, [window, width, height]);
    }
}

// Stands in for the audio. It says that it is active: the game asks before it plays some sounds, and a silent stand-in
// would hide them.
internal class Ear : DispatchProxy
{
    private Action<MethodInfo, object?[]> _heard = null!;

    public static IGameAudio Listen(Action<MethodInfo, object?[]> heard)
    {
        IGameAudio audio = Create<IGameAudio, Ear>();
        ((Ear)(object)audio)._heard = heard;
        return audio;
    }

    protected override object? Invoke(MethodInfo? method, object?[]? arguments)
    {
        _heard(method!, arguments ?? []);
        if (method!.Name == "get_" + nameof(IGameAudio.IsActive))
        {
            return true;
        }

        Type result = method.ReturnType;
        return result.IsValueType && result != typeof(void) ? Activator.CreateInstance(result) : null;
    }
}
