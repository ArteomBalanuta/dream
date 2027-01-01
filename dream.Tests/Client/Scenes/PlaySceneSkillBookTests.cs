using System.Reflection;
using System.Runtime.CompilerServices;
using Dream.Client.Scenes;
using Dream.Client.Skills;
using Dream.Multiplayer.Protocol;
using Dream.Multiplayer.Sessions;
using Dream.Rendering.SkillContracts;
using Dream.Server;
using Dream.Simulation.Content;
using Dream.Simulation.Players;
using Dream.Simulation.Runtime;
using Dream.Simulation.SkillContracts;
using Dream.Simulation.World;
using Dream.Tests.Integration;
using Dream.Tests.Server.Persistence.Migrations;
using Dream.Tests.Utilities;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Client.Scenes;

// The list of running casts of a real PlayScene (no GL). Casts are put into the book or sent as records,
// so nothing here depends on what a key press does.
public sealed class PlaySceneSkillBookTests
{
    private const string Dash = "skill.dash-strike";
    private const string Leap = "skill.leap-slam";
    private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic;

    private static IRunningCasts RunningCasts(PlayScene scene) =>
        (IRunningCasts)typeof(PlayScene).GetProperty("_runningCasts", Fields)!.GetValue(scene)!;

    private static T Field<T>(PlayScene scene, string name) => (T)typeof(PlayScene).GetField(name, Fields)!.GetValue(scene)!;

    private sealed class Fixture : IAsyncDisposable
    {
        private readonly MigrationTestDatabase _db = new();

        public WireLoopbackServer Server { get; private set; } = null!;

        public HeadlessPlayScene Client { get; private set; } = null!;

        public PlayScene Scene => Client.Scene;

        public CastBook Book => Field<CastBook>(Scene, "_castBook");

        public int Own => Field<int>(Scene, "_serverLocalActorId");

        public static async Task<Fixture> StartAsync()
        {
            Fixture fixture = new();
            DedicatedServerHost host = ServerBootstrap.CreateAuthoritativeHost(ServerBootstrap.CreatePersistenceBundle(
                fixture._db.DatabasePath, MigrationTestDatabase.InitScriptPath, start: new ServerStartOptions(null)));
            fixture.Server = await WireLoopbackServer.StartAsync(host);
            fixture.Client = await HeadlessPlayScene.JoinAsync(fixture.Server, "skill-book");
            fixture.Book.Subscribe(fixture.Scene.Events);
            Assert.NotEqual(0, fixture.Own);
            return fixture;
        }

        public void AskFor(PlayerInteractionMode mode, ulong command) =>
            Client.World.AdvancePredictionTick(
                command,
                1f / 64f,
                PlayerCommandFrame.CreateIdle(PlayerSessionId.LocalDefault, command) with
                {
                    RequestedMode = new PlayerModeSwitchIntent(mode)
                },
                default(PlayerSimulationTuning).WithAuthoritativeMovement());

        public async ValueTask DisposeAsync()
        {
            await Client.DisposeAsync();
            await Server.DisposeAsync();
            _db.Dispose();
        }
    }

    [Fact]
    public async Task The_List_Is_Always_There()
    {
        PlayScene bare = (PlayScene)RuntimeHelpers.GetUninitializedObject(typeof(PlayScene));
        IRunningCasts casts = RunningCasts(bare);
        Assert.Equal(0, casts.Count);
        Assert.Equal(0, casts.StrengtheningCount);
        Assert.False(casts.TryGetNewest(1, out _));
        Assert.Same(casts, RunningCasts(bare));
        Assert.Same(casts, Field<CastBook>(bare, "_castBook"));

        await using Fixture f = await Fixture.StartAsync();
        IRunningCasts before = RunningCasts(f.Scene);
        f.Scene.UpdateSkillCasting(null, null, default(Dream.Rendering.Core.WorldPointerState), gateOpen: true);
        f.Scene.AdvanceRunningCasts(1f / 64f);
        Assert.Same(before, RunningCasts(f.Scene));
        Assert.Same(before, f.Book);
    }

    [Fact]
    public async Task A_Mode_Request_Cuts_The_Own_Cast()
    {
        await using Fixture f = await Fixture.StartAsync();
        f.Book.StartLocal(Dash, f.Own, 990, Vector3.Zero, Vector3.UnitX, null);
        f.Scene.AdvanceRunningCasts(0f);

        f.Scene.EndOwnCastsOutOfCombat();
        Assert.Equal(float.PositiveInfinity, f.Book[0].EndedAtSeconds);

        // The server has not answered: the request alone ends the cast, once.
        f.AskFor(PlayerInteractionMode.Building, 1000);
        f.Scene.EndOwnCastsOutOfCombat();
        Assert.Equal(9f / 64f, f.Book[0].EndedAtSeconds);
        f.Scene.EndOwnCastsOutOfCombat();
        f.Scene.AdvanceRunningCasts(0f);
        f.Scene.EndOwnCastsOutOfCombat();
        Assert.Equal(9f / 64f, f.Book[0].EndedAtSeconds);

        // Back in Combat mode nothing ends.
        f.AskFor(PlayerInteractionMode.Combat, 1001);
        f.Book.StartLocal(Leap, f.Own, 1002, Vector3.Zero, Vector3.UnitX, null);
        f.Scene.EndOwnCastsOutOfCombat();
        f.Scene.AdvanceRunningCasts(0f);
        Assert.True(f.Book.TryGetNewest(f.Own, out RunningCast leap));
        Assert.Equal(float.PositiveInfinity, leap.EndedAtSeconds);
    }

    [Fact]
    public async Task A_Frame_Of_The_Scene_Allocates_Nothing()
    {
        await using Fixture f = await Fixture.StartAsync();
        f.Scene.AdvanceRunningCasts(0f);
        ulong start = (ulong)Field<Dream.Client.Presentation.ServerTickClock>(f.Scene, "_serverTickClock").RenderTick - 3;
        f.Book.StartLocal(Dash, f.Own, 0, Vector3.Zero, Vector3.UnitX, null);
        for (int i = 0; i < 20; i++)
        {
            f.Scene.Events.Publish(new CastStartReceived(
                new CastEventDelta(500 + i, SkillKind.LeapStrike, Vector3.Zero, Vector3.UnitX, 7f, Leap, start), start, false));
            f.Scene.Events.Publish(new StrengthenReceived(new StrengthenDelta(500 + i, start, start + 640, 25)));
        }

        // The first frame passes the marks of the start; none passes after it.
        f.Scene.AdvanceRunningCasts(1f / 64f);
        f.Scene.AdvanceRunningCasts(1f / 64f);
        Assert.Equal(21, f.Book.Count);

        AllocationAssert.AtMost(0, () => f.Scene.AdvanceRunningCasts(1f / 64f));

        Assert.Equal(21, f.Book.Count);
    }
}
