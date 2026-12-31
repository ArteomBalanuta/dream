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
using Dream.Rendering.LookContracts;
using Dream.Rendering.Post;
using Dream.Rendering.Ui;
using Dream.Server;
using Dream.Simulation.Content;
using Dream.Simulation.Runtime;
using Dream.Tests.Integration;
using Dream.Tests.Server.Persistence.Migrations;
using Dream.Tests.Support;
using Dream.Tests.Utilities;
using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;
using OpenTK.Windowing.Common;
using OpenTK.Windowing.GraphicsLibraryFramework;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Quickbar;

// The real game scene without its window: a PlayScene in the hidden context, joined to a server in this process. It is
// stepped by hand, so nothing waits for a clock, and it makes no sound: what it would play is written to Sounds.
// The test class belongs in RenderThreadAffinityCollection.
internal sealed class Stage
{
    private const int ReadyFrames = 900;

    private readonly WireLoopbackServer _server;
    private readonly PlayerSessionId _session;

    private Stage(string id, WireLoopbackServer server, PlayerSessionId session, PlayScene scene, GameSettings settings)
    {
        _server = server;
        _session = session;
        Scene = scene;
        Settings = settings;
        Late = new Late(id, scene, settings);
        Render = Late.Get<Render>(scene, "_render");
        Late = Late.With(Render);

        // The tests' content has no camps, and such a world removes every spawned enemy but one by day.
        World.EnemyContent = ContentCatalog.Shipped;
    }

    public PlayScene Scene { get; }

    public GameSettings Settings { get; }

    public Render Render { get; }

    public Late Late { get; }

    public WorldSessionRuntime World => _server.Runtime;

    // What the client's scene hears, and what the server's world says.
    public SceneEventHub Events => Late.Get<SceneEventHub>(Scene, "_events");

    public SceneEventHub ServerEvents => Late.Get<SceneEventHub>(World, "_events");

    // Every sound asked for, in order; At is null for one without a place.
    public List<(SoundId Id, Vector3? At, float Volume)> Sounds { get; } = [];

    public KeyboardState Keys { get; set; } = TestKeyboard.Down();

    public MouseState Mouse { get; } = (MouseState)Activator.CreateInstance(typeof(MouseState), nonPublic: true)!;

    // Runs before the server's tick in every step: the place to hold enemies still.
    public Action? BeforeTick { get; set; }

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

    // samples: what the scene is drawn with; 0 as the hidden window has it.
    public static void Run(string id, Action<Stage> act, int width = 960, int height = 640, int samples = 0)
    {
        HiddenGlContext.Run(() =>
        {
            FieldInfo current = typeof(GameAudio).GetField("s_current", BindingFlags.Static | BindingFlags.NonPublic)!;
            object audioBefore = current.GetValue(null)!;
            Action<UiFeedback>? feedbackBefore = UiInputRouter.Feedback;
            Stage? stage = null;
            using MigrationTestDatabase db = new();
            DedicatedServerHost host = ServerBootstrap.CreateAuthoritativeHost(ServerBootstrap.CreatePersistenceBundle(
                db.DatabasePath, MigrationTestDatabase.InitScriptPath, start: new ServerStartOptions(null)));
            WireLoopbackServer server = WireLoopbackServer.StartAsync(host).GetAwaiter().GetResult();
            try
            {
                ResizeWindow(width, height);
                current.SetValue(null, Late.StandIn(typeof(IGameAudio), (method, arguments) => stage?.Hear(method, arguments)));
                Task<ServerConnection> accept = server.Service.AcceptOnThreadPoolAsync();
                const string Name = "look-stage";
                RemoteClientSession session = RemoteClientSession.ConnectAsync(
                    new RemoteClientOptions("127.0.0.1", server.Port, Name, Name, Name, TestAccountTokens.For(Name)),
                    timeProvider: SlowedTestClock.Instance).GetAwaiter().GetResult();
                accept.WaitAsync(WireLoopbackServer.Timeout).GetAwaiter().GetResult();
                DesktopClientConfig config = new() { AudioEnabled = false };
                GameSettings settings = (GameSettings)new Late(id, config).Make(typeof(GameSettings), new Vector2i(width, height));
                using PlayScene scene = (PlayScene)new Late(id, config).Make(typeof(PlayScene), settings, session);
                stage = new Stage(id, server, new PlayerSessionId(Name), scene, settings);
                if (samples > 0)
                {
                    stage.Late.Set(scene, "_contextSamples", samples);
                }

                stage.WaitUntilReady();
                act(stage);
            }
            finally
            {
                LookSettings.Reset();
                current.SetValue(null, audioBefore);
                UiInputRouter.Feedback = feedbackBefore;
                server.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
        });
    }

    // One server tick, one update and one drawn frame at a time.
    public void Step(int frames = 1, double seconds = 1d / 60d)
    {
        // 2026-12-31: a frame time of zero makes ImGui assert in a message box, and the run hangs.
        Assert.True(seconds > 0d, "Stage.Step needs a frame time above zero");
        FrameEventArgs args = new(seconds);
        for (int i = 0; i < frames; i++)
        {
            BeforeTick?.Invoke();
            _server.TickAsync().GetAwaiter().GetResult();
            Late.Call(Scene, "Update", args, Keys, Mouse);
            Late.Call(Scene, "Render", args, true, Mouse, (Action<Vector2i>)(_ => { }));
        }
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

// A picture as numbers, first row at the top.
internal sealed class Shot(int width, int height, float[] bottomUp)
{
    public int Width { get; } = width;

    public int Height { get; } = height;

    public Vector3 this[int x, int y]
    {
        get
        {
            int i = (((Height - 1 - y) * Width) + x) * 3;
            return new Vector3(bottomUp[i], bottomUp[i + 1], bottomUp[i + 2]);
        }
    }

    public static float Luma(Vector3 rgb) => (0.2126f * rgb.X) + (0.7152f * rgb.Y) + (0.0722f * rgb.Z);

    // The mean colour of a rectangle, cut off at the edge of the picture.
    public Vector3 Mean(int x, int y, int width, int height)
    {
        Vector3 sum = Vector3.Zero;
        int count = 0;
        for (int row = Math.Max(y, 0); row < Math.Min(y + height, Height); row++)
        {
            for (int column = Math.Max(x, 0); column < Math.Min(x + width, Width); column++)
            {
                sum += this[column, row];
                count++;
            }
        }

        Assert.True(count > 0, $"the rectangle {x},{y} {width}x{height} lies outside the picture");
        return sum / count;
    }

    // For looking at a picture while a test is written; never left in a test.
    public void Save(string path)
    {
        using SixLabors.ImageSharp.Image<SixLabors.ImageSharp.PixelFormats.Rgb24> image = new(Width, Height);
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                Vector3 c = Vector3.Clamp(this[x, y], Vector3.Zero, Vector3.One) * 255f;
                image[x, y] = new SixLabors.ImageSharp.PixelFormats.Rgb24((byte)c.X, (byte)c.Y, (byte)c.Z);
            }
        }

        SixLabors.ImageSharp.ImageExtensions.SaveAsPng(image, path);
    }
}
