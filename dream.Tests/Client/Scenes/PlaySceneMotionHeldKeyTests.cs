using System.Reflection;
using Dream.Application;
using Dream.Assets;
using Dream.Client.Input;
using Dream.Client.Presentation;
using Dream.Client.Scenes;
using Dream.Client.World;
using Dream.Multiplayer.Sessions;
using Dream.Rendering.Animation;
using Dream.Rendering.Contracts;
using Dream.Server;
using Dream.Simulation.Players;
using Dream.Simulation.Runtime;
using Dream.Simulation.World;
using Dream.Tests.Integration;
using Dream.Tests.Server.Persistence.Migrations;
using OpenTK.Mathematics;
using OpenTK.Windowing.GraphicsLibraryFramework;
using Xunit;

namespace Dream.Tests.Client.Scenes;

// What the figure shows while a key is held and its body stands, or turns back: real keys, the scene's input
// filters, prediction ticks and physics, CollectActorInputs, and motion with the shipped clips.
public sealed class PlaySceneMotionHeldKeyTests
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;

    private const float StandsBelow = .21f;

    [Theory]
    [InlineData(Keys.W, true)]
    [InlineData(Keys.Space, false)]
    [InlineData(Keys.LeftControl, false)]
    public async Task AFigureWhoseBodyStands_Idles_WhileAKeyIsHeld(Keys held, bool wall)
    {
        await using Run run = await Run.StartAsync();
        if (wall)
        {
            run.BuildRing(3);
        }

        run.Frames(30, [Keys.W]);
        AssertGait(run);

        int moving = 0;
        while (run.Speed >= StandsBelow || moving == 0)
        {
            run.Frames(1, [held]);
            Assert.True(++moving < 600, $"The body never stands: {run.Say()}");
        }

        // A jump counts from its landing: in the air the second does not run.
        int standing = 0, frames = 0;
        while (run.Pose.Report.Clip != "idle")
        {
            run.Frames(1, [held]);
            standing += run.Last.Grounded ? 1 : 0;
            Assert.True(standing < 60 && ++frames < 600, $"One second after its body stands the figure still moves: {run.Say()}");
        }

        for (int i = 0; i < 60; i++)
        {
            run.Frames(1, [held]);
            Assert.Equal("idle", run.Pose.Report.Clip);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AReversal_NeverShowsIdle(bool running)
    {
        await using Run run = await Run.StartAsync();
        Keys[] sprint = running ? [Keys.LeftShift] : [];
        run.Frames(60, [Keys.W, .. sprint]);
        Vector3 before = run.Last.Velocity;
        int slow = 0;
        for (int i = 0; i < 60; i++)
        {
            run.Frames(1, [Keys.S, .. sprint]);
            slow += run.Speed < StandsBelow ? 1 : 0;
            AssertGait(run);
        }

        Assert.True(slow > 0, "The body never passed through a standstill.");
        Assert.True(Vector3.Dot(before, run.Last.Velocity) < 0f, "The body did not turn back.");
    }

    // Any gait: the clips of the legs that travel.
    private static void AssertGait(Run run) => Assert.Matches("^(forward|back|left|right)-", run.Pose.Report.Clip);

    private sealed class Run : IAsyncDisposable
    {
        private readonly PlayerCommandOneShotInputFilter _filter = new();
        private MigrationTestDatabase _db = null!;
        private WireLoopbackServer _server = null!;
        private HeadlessPlayScene _client = null!;
        private ActorMotionSystem _motion = null!;
        private ulong _tick = 1000;
        private double _time;
        private double _rest;

        public float Speed => Last.Velocity.Xz.Length;

        public ActorMotionInputs Last { get; private set; }

        public ActorPose Pose
        {
            get
            {
                Assert.True(_motion.TryGet(new ActorKey(ActorKind.LocalPlayer, 0), out ActorPose? pose));
                return pose!;
            }
        }

        public static async Task<Run> StartAsync()
        {
            Run run = new() { _db = new MigrationTestDatabase() };
            DedicatedServerHost host = ServerBootstrap.CreateAuthoritativeHost(ServerBootstrap.CreatePersistenceBundle(
                run._db.DatabasePath, MigrationTestDatabase.InitScriptPath, start: new ServerStartOptions(null)));
            run._server = await WireLoopbackServer.StartAsync(host);
            run._client = await HeadlessPlayScene.JoinAsync(run._server, "held-key");
            run._client.World.SetAuthoritativeInteractionMode(PlayerInteractionMode.Combat);
            run.Set("_localLastHealth", -1);
            run.Set("_localLastAttackSeconds", double.NegativeInfinity);
            Map map = run._client.World.Map;
            for (int x = 0; x < map.Width; x++)
            for (int y = 1; y < map.Height; y++)
            for (int z = 0; z < map.Depth; z++)
            {
                if (map.TryGetCubeAtCell(x, y, z) is { } cube)
                {
                    map.RemoveCube(cube);
                }
            }

            run._client.World.Player.SetWorldPosition(new Vector3(map.Width / 2 + .5f, 1.5f, map.Depth / 2 + .5f));
            string animations = Path.GetDirectoryName(AssetPaths.Animation("actions.json"))!;
            run._motion = new ActorMotionSystem(animations, Assert.Fail);
            Assert.True(SpinWait.SpinUntil(() => run._motion.PendingClips == 0, TimeSpan.FromSeconds(30)));
            return run;
        }

        public void BuildRing(int away)
        {
            Map map = _client.World.Map;
            int cx = map.Width / 2, cz = map.Depth / 2;
            for (int d = -away; d <= away; d++)
            for (int y = 1; y <= 2; y++)
            foreach ((int x, int z) in ((int, int)[])[(cx + d, cz - away), (cx + d, cz + away), (cx - away, cz + d), (cx + away, cz + d)])
            {
                map.TryAddCube(new Vector3(x, y, z), isStatic: true);
            }
        }

        public void Frames(int count, Keys[] held)
        {
            ClientWorldSession world = _client.World;
            MethodInfo isMoving = typeof(PlayScene).GetMethod("IsMoving", Any)!;
            for (int i = 0; i < count; i++)
            {
                double dt = 1d / 60d;
                _time += dt;
                Set("_clientPresentationTimeSeconds", _time);
                // Follows the command frame and prediction ticks of PlayScene.Update, which itself needs Render.
                PlayerCommandFrame frame = PlayerController.CaptureCommandFrame(
                    world.LocalPlayerSessionId, 0, held.Contains, true, false, out Vector2 axes);
                if (axes != Vector2.Zero)
                {
                    frame = frame with { MoveIntent = frame.MoveIntent with { ForwardAxis = 1f, StrafeAxis = 0f } };
                }

                frame = _filter.Filter(frame);
                Set("_localPlayerWasMoving", isMoving.Invoke(null, [frame.MoveIntent])!);
                for (_rest += dt; _rest >= SimulationClock.FixedDeltaSeconds; _rest -= SimulationClock.FixedDeltaSeconds)
                {
                    PlayerCommandFrame command = frame;
                    if (axes != Vector2.Zero)
                    {
                        (float forward, float strafe) = PlayerController.Project(axes, world.Player.Camera.Front);
                        command = frame with { MoveIntent = frame.MoveIntent with { ForwardAxis = forward, StrafeAxis = strafe } };
                    }

                    world.AdvancePredictionTick(_tick++, SimulationClock.FixedDeltaSeconds, command, PlayerSimulationTuning.AuthoritativeDefault);
                    frame = frame with { MoveIntent = frame.MoveIntent with { JumpPressed = false } };
                }

                world.CapturePresentationState(64f, (float)_rest, CameraViewMode.Isometric, frameSeconds: (float)dt);
                ReadOnlySpan<ActorMotionInputs> inputs = _client.Scene.CollectActorInputs(true, []);
                Last = inputs[0];
                _motion.Advance(inputs, (float)dt);
            }
        }

        public string Say() =>
            $"clip {Pose.Report.Clip} phase {Pose.Report.Phase:0.####} speed {Last.Velocity.Xz.Length:0.###} intent {Last.MoveIntent} grounded {Last.Grounded} at {Last.Position}";

        private void Set(string field, object value) => typeof(PlayScene).GetField(field, Any)!.SetValue(_client.Scene, value);

        public async ValueTask DisposeAsync()
        {
            await _client.DisposeAsync();
            await _server.DisposeAsync();
            _db.Dispose();
        }
    }
}
