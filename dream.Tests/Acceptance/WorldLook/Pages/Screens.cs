using System.Diagnostics;
using System.Reflection;
using Dream.Application;
using Dream.Client.Menu;
using Dream.Client.Networking;
using Dream.Client.Startup;
using Dream.Configuration;
using Dream.Rendering.Ui;
using Dream.Rendering.Ui.Menu;
using Dream.Tests.Support;
using ImGuiNET;
using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;
using OpenTK.Windowing.Common;
using OpenTK.Windowing.GraphicsLibraryFramework;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Pages;

internal sealed record OptionsFrame(Shot Picture, List<string> RowLabels);

// Windows: the ImGui windows of the screen. Back: whether a click somewhere was answered as "back".
internal sealed record ConnectionFrame(Shot Picture, string[] Windows, bool Back);

// The main menu after a session ended. Words: its text without spaces, line after line. Back: whether it is, or leads
// back to, the first page of the menu.
internal sealed record MenuFrame(Shot Picture, string[] Windows, string Words, bool Back);

// The screens outside a game, drawn once in the hidden context and shared by the tests that look at them.
internal static class Screens
{
    // Layout scale 2, so that shipped art is drawn from a whole mip level.
    private const int Width = 1280;
    private const int Height = 960;

    private static readonly object Gate = new();
    private static OptionsFrame? s_options;
    private static ConnectionFrame? s_connect;
    private static ConnectionFrame? s_ended;
    private static MenuFrame? s_endedMenu;

    public const string SessionEndReason = "The server closed the connection.";

    public static OptionsFrame Options(string id)
    {
        lock (Gate)
        {
            return s_options ??= DrawOptions(id);
        }
    }

    public static ConnectionFrame Connect(string id)
    {
        lock (Gate)
        {
            return s_connect ??= DrawConnection(id, sessionEndReason: null);
        }
    }

    public static ConnectionFrame SessionEnd(string id)
    {
        lock (Gate)
        {
            return s_ended ??= DrawConnection(id, SessionEndReason);
        }
    }

    // What a player with the menu gets when a session ends.
    public static MenuFrame SessionEndMenu(string id)
    {
        lock (Gate)
        {
            return s_endedMenu ??= DrawEndedMenu(id);
        }
    }

    private static OptionsFrame DrawOptions(string id)
    {
        OptionsFrame? frame = null;
        HiddenGlContext.Run(() =>
        {
            Resize(Width, Height);
            (Late late, List<MenuOptionRow> rows, List<string> labels) = OptionRows(id);
            object? renderer = late.Call(typeof(MenuUiRenderer), "TryCreate");
            Assert.True(renderer != null, $"{id}: the menu renderer cannot be created: {late.LastArguments.FirstOrDefault()}");
            using IDisposable owned = (IDisposable)renderer!;
            Action<MenuWidgets> build = widgets => late.Call(typeof(OptionsPanel), "Build", widgets, rows, false);
            bool Draw()
            {
                Clear(Width, Height);
                return (bool)late.Call(renderer, "Draw", Width, Height, 0f, default(UiPointer), build)!;
            }

            bool drawn = false;
            for (int i = 0; i < 2000 && !drawn; i++)
            {
                drawn = Draw();
                if (!drawn)
                {
                    Thread.Sleep(2);
                }
            }

            Assert.True(drawn, $"{id}: the Options screen was not drawn");
            KeepDrawing(TimeSpan.FromSeconds(0.5), () => drawn = Draw());
            frame = new OptionsFrame(Picture(), labels);
        });
        return frame!;
    }

    // Every list of rows the menu can be given, so that rows moved to a page of their own count too: the labels of all,
    // and the rows of the Options page.
    private static (Late Late, List<MenuOptionRow> Rows, List<string> Labels) OptionRows(string id)
    {
        DesktopClientConfig config = new() { AudioEnabled = false };
        Late late = new(id, config);
        GameSettings settings = (GameSettings)late.Make(typeof(GameSettings), new Vector2i(Width, Height));
        late = late.With(settings, (Action)(() => { }));

        List<MenuOptionRow> rows = [];
        List<string> labels = [];
        foreach (string name in typeof(MenuOptionRows).GetMethods(BindingFlags.Static | BindingFlags.Public)
                     .Where(m => m.ReturnType == typeof(List<MenuOptionRow>)).Select(m => m.Name).Distinct())
        {
            List<MenuOptionRow> list = (List<MenuOptionRow>)late.Call(typeof(MenuOptionRows), name)!;
            labels.AddRange(list.Select(row => late.Get<string>(row, "Label")));
            if (name == "CreateStandard")
            {
                rows = list;
            }
        }

        return (late, rows, labels);
    }

    private static MenuFrame DrawEndedMenu(string id)
    {
        MenuFrame? frame = null;
        HiddenGlContext.Run(() =>
        {
            Resize(Width, Height);
            (Late late, List<MenuOptionRow> rows, _) = OptionRows(id);
            // Stand-ins: nothing listens, nothing is dialled and no server is started.
            NetworkSessionCoordinator coordinator = new(
                (ILocalServerHandle)Late.StandIn(typeof(ILocalServerHandle)),
                (IRemoteSessionConnector)Late.StandIn(typeof(IRemoteSessionConnector)));
            SinglePlayerLauncher launcher = new(
                coordinator, (ILocalServerHandle)Late.StandIn(typeof(ILocalServerHandle)), null, () => "tester");

            object? renderer = late.Call(typeof(MenuUiRenderer), "TryCreate");
            Assert.True(renderer != null, $"{id}: the menu renderer cannot be created: {late.LastArguments.FirstOrDefault()}");
            using IDisposable owned = (IDisposable)renderer!;
            object scene = late.Make(late.Type(nameof(MainMenuScene)), launcher, rows, SessionEndReason);

            // A context of this screen's own, so that no window of an earlier scene is counted and one of this screen is.
            IntPtr before = ImGui.GetCurrentContext();
            IntPtr context = ImGui.CreateContext();
            try
            {
                ImGui.SetCurrentContext(context);
                ImGui.GetIO().DisplaySize = new System.Numerics.Vector2(Width, Height);
                ImGui.GetIO().Fonts.GetTexDataAsRGBA32(out IntPtr _, out _, out _, out _);
                void Step(UiPointer pointer)
                {
                    late.Call(scene, "Update");
                    Clear(Width, Height);
                    ImGui.NewFrame();
                    late.Call(scene, "Render", renderer, Width, Height, 0f, pointer);
                    ImGui.Render();
                }

                for (int i = 0; i < 2000 && !late.Get<bool>(renderer, "IsReady"); i++)
                {
                    Step(default);
                    Thread.Sleep(2);
                }

                Assert.True(late.Get<bool>(renderer, "IsReady"), $"{id}: the main menu was not drawn");
                KeepDrawing(TimeSpan.FromSeconds(0.5), () => Step(default));
                Shot picture = Picture();
                string[] windows = ImGuiWindows.Drawn();
                HudReader reader = new(late, late.Get<UiBatch>(renderer, "_batch"), late.Get<UiAtlasStore>(renderer, "_atlas").Table!);
                string words = string.Concat(reader.Lines().Select(line => line.Text));
                Step(default);
                frame = new MenuFrame(picture, windows, words, LeadsToRoot(late, scene, Step));
            }
            finally
            {
                ImGui.SetCurrentContext(before);
                ImGui.DestroyContext(context);
            }
        });
        return frame!;
    }

    // A page fades and slides in, and one step counts for little time: draw frame after frame until the time has passed.
    private static void KeepDrawing(TimeSpan time, Action draw)
    {
        Stopwatch watch = Stopwatch.StartNew();
        do
        {
            Thread.Sleep(2);
            draw();
        }
        while (watch.Elapsed < time);
    }

    private static bool LeadsToRoot(Late late, object scene, Action<UiPointer> step)
    {
        bool AtRoot() => late.Get<MenuScreen>(scene, "Screen") == MenuScreen.Root;
        if (AtRoot())
        {
            return true;
        }

        late.Call(scene, "HandleKey", MenuKey.Escape);
        for (int y = Height / 5; y < Height && !AtRoot(); y += 12)
        {
            for (int x = Width / 5; x < Width * 4 / 5 && !AtRoot(); x += 24)
            {
                step(Pointer(x, y, down: false));
                step(Pointer(x, y, down: true));
                step(Pointer(x, y, down: false));
            }
        }

        return AtRoot();
    }

    private static UiPointer Pointer(int x, int y, bool down) => new(new Vector2(x, y), down, RightDown: false, Interactive: true);

    private static ConnectionFrame DrawConnection(string id, string? sessionEndReason)
    {
        ConnectionFrame? frame = null;
        HiddenGlContext.Run(() =>
        {
            Resize(Width, Height);
            // Stand-ins: nothing listens and nothing is dialled.
            NetworkSessionCoordinator coordinator = new(
                (ILocalServerHandle)Late.StandIn(typeof(ILocalServerHandle)),
                (IRemoteSessionConnector)Late.StandIn(typeof(IRemoteSessionConnector)));
            ClientConnectionOptions options = new("127.0.0.1", "1", "tester");
            Late late = new(id);
            Type type = late.Type(nameof(StartupConnectionScene));
            // The base has two switches, autoConnectUsesInitialOptions and allowBack; only the second is wanted.
            int switches = type.GetConstructors().Max(c => c.GetParameters().Count(p => p.ParameterType == typeof(bool)));
            List<object?> arguments = [new Vector2i(Width, Height), coordinator, options];
            if (sessionEndReason != null)
            {
                arguments.Add(sessionEndReason);
            }

            arguments.AddRange(switches > 1 ? [false, true] : [true]);
            object scene = late.Make(type, [.. arguments]);
            using IDisposable owned = (IDisposable)scene;
            MouseState mouse = (MouseState)Activator.CreateInstance(typeof(MouseState), nonPublic: true)!;
            KeyboardState keys = TestKeyboard.Down();
            void Step()
            {
                late.Call(scene, "Update");
                Clear(Width, Height);
                late.Call(scene, "Render", new FrameEventArgs(1d / 60d), true, mouse, keys);
            }

            // This scene says nothing about art that is still loading, so it gets longer than a fade takes.
            KeepDrawing(TimeSpan.FromSeconds(2), Step);

            Shot picture = Picture();
            string[] windows = ImGuiWindows.Drawn();
            frame = new ConnectionFrame(picture, windows, AnswersBack(late, scene, mouse, Step));
        });
        return frame!;
    }

    // Clicks across the screen until the scene reports a press of Back, wherever the design puts it.
    private static bool AnswersBack(Late late, object scene, MouseState mouse, Action step)
    {
        for (int y = Height / 5; y < Height; y += 12)
        {
            for (int x = Width / 5; x < Width * 4 / 5; x += 24)
            {
                Point(mouse, x, y, down: false);
                step();
                Point(mouse, x, y, down: true);
                step();
                Point(mouse, x, y, down: false);
                step();
                if ((bool)late.Call(scene, "TryTakeBackRequest")!)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static void Point(MouseState mouse, int x, int y, bool down)
    {
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        typeof(MouseState).GetProperty(nameof(MouseState.Position), Any)!.SetValue(mouse, new Vector2(x, y));
        PropertyInfo button = typeof(MouseState).GetProperties(Any)
            .Single(p => p.GetIndexParameters() is [{ ParameterType: var type }] && type == typeof(MouseButton));
        button.SetValue(mouse, down, [MouseButton.Left]);
    }

    private static void Clear(int width, int height)
    {
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
        GL.Viewport(0, 0, width, height);
        GL.ClearColor(0f, 0f, 0f, 1f);
        GL.Clear(ClearBufferMask.ColorBufferBit);
    }

    private static Shot Picture()
    {
        float[] rgb = new float[Width * Height * 3];
        GL.PixelStore(PixelStoreParameter.PackAlignment, 1);
        GL.ReadPixels(0, 0, Width, Height, PixelFormat.Rgb, PixelType.Float, rgb);
        GL.PixelStore(PixelStoreParameter.PackAlignment, 4);
        return new Shot(Width, Height, rgb);
    }

    // As Stage does it: the window stays hidden, only the size of what is drawn into changes.
    private static void Resize(int width, int height)
    {
        object window = typeof(GLFW).GetMethod(nameof(GLFW.GetCurrentContext))!.Invoke(null, null)!;
        typeof(GLFW).GetMethod(nameof(GLFW.SetWindowSize))!.Invoke(null, [window, width, height]);
    }
}
