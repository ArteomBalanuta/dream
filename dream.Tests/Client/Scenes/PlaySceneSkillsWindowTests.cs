using System.Reflection;
using Dream.Client.Networking;
using Dream.Client.Scenes;
using Dream.Rendering.SkillUi;
using Dream.Rendering.Ui;
using Dream.Server;
using Dream.Tests.Integration;
using Dream.Tests.Server.Persistence.Migrations;
using Dream.Tests.Support;
using Xunit;

namespace Dream.Tests.Client.Scenes;

// The skills window's key with a real PlayScene (no GL) behind a loopback server.
public sealed class PlaySceneSkillsWindowTests
{
    private sealed class Fixture : IAsyncDisposable
    {
        private readonly MigrationTestDatabase _db = new();

        public WireLoopbackServer Server { get; private set; } = null!;

        public HeadlessPlayScene Client { get; private set; } = null!;

        public PlayScene Scene => Client.Scene;

        public static async Task<Fixture> StartAsync()
        {
            Fixture fixture = new();
            DedicatedServerHost host = ServerBootstrap.CreateAuthoritativeHost(ServerBootstrap.CreatePersistenceBundle(
                fixture._db.DatabasePath, MigrationTestDatabase.InitScriptPath, start: new ServerStartOptions(null)));
            fixture.Server = await WireLoopbackServer.StartAsync(host);
            fixture.Client = await HeadlessPlayScene.JoinAsync(fixture.Server, "skills-window");
            return fixture;
        }

        public async ValueTask DisposeAsync()
        {
            SkillsWindow.Current = null;
            await Client.DisposeAsync();
            await Server.DisposeAsync();
            _db.Dispose();
        }
    }

    private static void Update(PlayScene scene, bool key, bool gate = true, bool classic = true) =>
        scene.UpdateSkillsWindow(key, gate, classic);

    // The key goes up and down again.
    private static void Press(PlayScene scene, bool gate = true, bool classic = true)
    {
        Update(scene, false, gate, classic);
        Update(scene, true, gate, classic);
    }

    private static bool IsOpen => SkillsWindow.Current is { IsOpen: true };

    // What the HUD does each frame.
    private static void Hud() => SkillsWindow.TakeDrop(new NullUiInput(), UiLayout.Create(1280, 720, 0f));

    [Fact]
    public async Task The_Key_Opens_And_Closes()
    {
        await using Fixture f = await Fixture.StartAsync();
        SkillsWindow.Current = null;

        Update(f.Scene, false);
        Assert.NotNull(SkillsWindow.Current);
        Hud();
        Assert.True(SkillsWindow.Current!.Hosted);

        Press(f.Scene);
        Assert.True(IsOpen);
        Update(f.Scene, true);
        Update(f.Scene, true);
        Assert.True(IsOpen);
        Press(f.Scene);
        Assert.False(IsOpen);

        Press(f.Scene);
        Assert.True(f.Scene.CloseSkillsWindow());
        Assert.False(IsOpen);
        Assert.False(f.Scene.CloseSkillsWindow());
    }

    [Fact]
    public async Task The_Admin_Hud_Closes_The_Window()
    {
        await using Fixture f = await Fixture.StartAsync();
        SkillsWindow.Current = null;
        Update(f.Scene, false);
        Hud();
        Press(f.Scene);
        Assert.True(IsOpen);

        Update(f.Scene, false, classic: false);
        Assert.False(IsOpen);
        Update(f.Scene, false);
        Assert.False(IsOpen);
        Assert.False(f.Scene.TryEscapeSkills());
    }

    [Fact]
    public async Task What_Blocks_The_Key()
    {
        await using Fixture f = await Fixture.StartAsync();
        SkillsWindow.Current = null;

        // Before the HUD has called TakeDrop nobody would see the window.
        Press(f.Scene);
        Assert.NotNull(SkillsWindow.Current);
        Assert.False(IsOpen);
        Hud();

        Press(f.Scene, gate: false);
        Assert.False(IsOpen);
        // Held across the closed gate: it counts as down already.
        Update(f.Scene, true);
        Assert.False(IsOpen);
        Press(f.Scene, classic: false);
        Assert.False(IsOpen);
        Update(f.Scene, true);
        Assert.False(IsOpen);
        Press(f.Scene);
        Assert.True(IsOpen);

        // Another session id: a new state, closed, which the HUD has not called yet.
        SkillsWindowState first = SkillsWindow.Current!;
        FieldInfo remote = typeof(PlayScene).GetField("_remoteClient", BindingFlags.Instance | BindingFlags.NonPublic)!;
        RemoteClientSession own = (RemoteClientSession)remote.GetValue(f.Scene)!;
        await using HeadlessPlayScene second = await HeadlessPlayScene.JoinAsync(f.Server, "skills-window-2");
        SkillsWindow.Current = first;
        remote.SetValue(f.Scene, second.Session);
        Update(f.Scene, false);
        Assert.NotSame(first, SkillsWindow.Current);
        Assert.False(IsOpen);
        Assert.False(SkillsWindow.Current!.Hosted);
        remote.SetValue(f.Scene, own);
        Update(f.Scene, false);

        // A lost connection does the same, once.
        Hud();
        Press(f.Scene);
        Assert.True(IsOpen);
        SkillsWindowState before = SkillsWindow.Current!;
        await f.Client.Session.DisposeAsync();
        Update(f.Scene, false);
        SkillsWindowState after = SkillsWindow.Current!;
        Assert.NotSame(before, after);
        Assert.False(after.IsOpen);
        Update(f.Scene, false);
        Assert.Same(after, SkillsWindow.Current);
    }
}
