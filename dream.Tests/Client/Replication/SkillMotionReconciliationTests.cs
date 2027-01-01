using OpenTK.Mathematics;
using Xunit;
using Dream.Client.Replication;
using Dream.Client.World;
using Dream.Multiplayer.Sessions;
using Dream.Simulation.Combat;
using Dream.Simulation.Players;
using Dream.Simulation.Runtime;
using Dream.Simulation.SkillContracts;
using Dream.Simulation.World;
using Dream.Simulation.World.MapSources;
using Dream.Tests.Simulation.SkillMovement;
using Vector3 = OpenTK.Mathematics.Vector3;

namespace Dream.Tests.Client.Replication;

// The client's prediction of a cast against the server's seat, which MotionRig steps. Both settle for 32 ticks,
// so command 33 is the first one of a cast.
public class SkillMotionReconciliationTests
{
    private const ulong Cast = 33;

    [Theory]
    [InlineData(SkillMotionKind.Dash, 0)]
    [InlineData(SkillMotionKind.Dash, 8)]
    [InlineData(SkillMotionKind.Leap, 0)]
    [InlineData(SkillMotionKind.Leap, 8)]
    public void The_Same_Cast_Needs_No_Correction(SkillMotionKind kind, int delay)
    {
        using Pair pair = new();
        pair.Begin(kind == SkillMotionKind.Dash ? MotionRig.Dash : MotionRig.Leap, serverToo: true);

        for (int i = 0; i < 70; i++)
        {
            pair.Tick(forward: 1f);
            pair.AssertNoCorrection(pair.LastTick - (ulong)delay);
        }

        MotionRig.AssertAt(pair.Server.Position, pair.Place, 0.05f);
        Assert.True(pair.Place.X > 15f, $"travelled to {pair.Place}");
    }

    // The server never starts the cast. Refused before the take-off nothing moves; after it the body returns once.
    [Theory]
    [InlineData(4, false)]
    [InlineData(12, false)]
    [InlineData(19, true)]
    [InlineData(40, true)]
    public void A_Refusal_Gives_One_Correction(int ticksBeforeRefusal, bool farAway)
    {
        using Pair pair = new();
        Vector3 takeOff = pair.Place;
        pair.Begin(MotionRig.Dash, serverToo: false);
        for (int i = 0; i < ticksBeforeRefusal; i++)
        {
            pair.Tick(forward: 1f);
            if (i == 2)
            {
                pair.AssertNoCorrection(pair.LastTick);
            }
        }

        Vector3 predicted = pair.Place;
        pair.Runtime.EndSkillMotion(Cast);
        Assert.False(pair.Runtime.Player.SkillMotion.State.IsActive);
        pair.Apply(Cast + 3);

        float away = (predicted - pair.Server.Position).Length;
        if (ticksBeforeRefusal < 6)
        {
            MotionRig.AssertAt(predicted, pair.Place, 0.01f);
            Assert.Equal(Vector3.Zero, pair.Reconciler.PendingOffset);
        }
        else if (away < ClientPredictionReconciler.DefaultSnapDistance)
        {
            Assert.False(farAway);
            MotionRig.AssertAt(predicted, pair.Place, 0.01f);
            MotionRig.AssertAt(pair.Server.Position - predicted, pair.Reconciler.PendingOffset, 0.05f);
            pair.Drain();
        }
        else
        {
            Assert.True(farAway);
            Assert.Equal(Vector3.Zero, pair.Reconciler.PendingOffset);
        }

        if (ticksBeforeRefusal >= 6)
        {
            MotionRig.AssertAt(pair.Server.Position, pair.Place, 0.05f);
        }

        if (ticksBeforeRefusal == 40)
        {
            // Walked on after the hold: the walk stays, from the take-off instead of the end of the way.
            Assert.True(pair.Place.X > takeOff.X + 0.2f, $"at {pair.Place}");
        }

        for (int i = 0; i < 30; i++)
        {
            pair.Tick(forward: 1f);
            pair.AssertNoCorrection(pair.LastTick);
        }
    }

    [Fact]
    public void A_Snap_Keeps_The_Motion()
    {
        using Pair pair = new();
        pair.Begin(MotionRig.Leap, serverToo: true);
        for (int i = 0; i < 25; i++)
        {
            pair.Tick();
        }

        Vector3 server = pair.Server.Position + new Vector3(0f, 0f, 3.5f);
        pair.Apply(pair.LastTick, server);

        MotionRig.AssertAt(server, pair.Place, 0.01f);
        Assert.True(pair.Runtime.Player.SkillMotion.State.IsTravelling);
        Assert.Equal(0, pair.Reconciler.DiscardedReplays);
    }

    [Fact]
    public void A_Discarded_Replay_Ends_The_Motion()
    {
        using Pair pair = new();
        pair.Begin(MotionRig.Leap, serverToo: true);
        for (int i = 0; i < 25; i++)
        {
            pair.Tick();
        }

        pair.Apply(pair.LastTick, pair.Server.Position + new Vector3(0f, 0f, 7f));

        Assert.Equal(1, pair.Reconciler.DiscardedReplays);
        Assert.False(pair.Runtime.Player.SkillMotion.State.IsActive);
    }

    [Fact]
    public void Death_Ends_The_Motion()
    {
        using Pair pair = new();
        pair.Begin(MotionRig.Leap, serverToo: true);
        for (int i = 0; i < 25; i++)
        {
            pair.Tick();
        }

        pair.Apply(pair.LastTick, health: 0);

        Assert.False(pair.Runtime.Player.SkillMotion.State.IsActive);
    }

    internal static ServerSnapshotEnvelope Snapshot(
        ClientWorldSession runtime, Vector3 position, ulong acknowledged, int health = 100)
    {
        return new ServerSnapshotEnvelope(
            40,
            new Dictionary<string, ulong> { [runtime.LocalPlayerSessionId.Value] = acknowledged },
            [
                new ActorSnapshot(
                    runtime.Player.Combatant.Actor.Id,
                    CreatureKind.Player,
                    runtime.LocalPlayerSessionId.Value,
                    position,
                    Vector3.UnitX,
                    health,
                    100,
                    health > 0)
            ],
            PlayerInteractionMode.Combat,
            null,
            Array.Empty<WorldMutationDelta>(),
            Array.Empty<DamageEventDelta>());
    }

    // A client wired as the scene wires it, and the server's seat fed with its commands.
    private sealed class Pair : IDisposable
    {
        private static readonly PlayerSimulationTuning Tuning = PlayerSimulationTuning.AuthoritativeDefault;
        private readonly ClientCommandTickStream _stream = new(new PlayerSessionId("mover"));
        private readonly Dictionary<ulong, Vector3> _serverPlaces = [];

        public Pair()
        {
            Runtime = new ClientWorldSession(40, new Vector3(10.5f, 1.5f, 20.5f), new SceneEventHub());
            Server = new MotionRig();
            // The flat floor the rig's seat stands on, without the startup terrain of a client's first map.
            Runtime.RebuildMapForWorld(
                Runtime.World,
                new GeneratedMapSource(
                    new MapDefinition(40, 8, 40, WorldMapSource.Generated, WorldGeneratorCatalog.DefaultKey, WorldGeneratorCatalog.DefaultVersion),
                    enrichTerrain: false));
            _stream.ObserveSkillMotion(Runtime.Player.SkillMotion);
            for (int i = 0; i < 32; i++)
            {
                TickClient(0f);
            }

            for (ulong tick = 1; tick <= LastTick; tick++)
            {
                _serverPlaces[tick] = Server.Position;
            }

            // The first snapshot hands the reconciler the motion.
            Apply(LastTick);
        }

        public ClientWorldSession Runtime { get; }

        public MotionRig Server { get; }

        public ClientPredictionReconciler Reconciler { get; } = new();

        public ulong LastTick => _stream.LastTick;

        public Vector3 Place => Runtime.Player.GetWorldPosition();

        public void Begin(SkillMotionSpec spec, bool serverToo)
        {
            SkillMotionStart start = new(spec, Cast, Vector3.UnitX, Place + new Vector3(7f, 0f, 0f));
            Assert.Equal(SkillMotionRefusal.None, Runtime.BeginSkillMotion(start));
            if (serverToo)
            {
                Assert.Equal(
                    SkillMotionRefusal.None,
                    Server.Begin(spec, Vector3.UnitX, Server.Position + new Vector3(7f, 0f, 0f)));
            }
        }

        public void Tick(float forward = 0f)
        {
            PlayerCommandFrame command = TickClient(forward);
            Server.Tick(forward: command.MoveIntent.ForwardAxis, facing: Vector3.UnitX);
            _serverPlaces[command.Sequence] = Server.Position;
        }

        public void Apply(ulong acknowledged, Vector3? position = null, int health = 100)
        {
            ClientCorrectionApplier.ApplySnapshotToRuntime(
                Runtime,
                Snapshot(Runtime, position ?? _serverPlaces[acknowledged], acknowledged, health),
                Runtime.LocalPlayerSessionId.Value,
                Reconciler);
        }

        public void AssertNoCorrection(ulong acknowledged)
        {
            Vector3 before = Place;
            Apply(acknowledged);
            MotionRig.AssertAt(before, Place);
            Assert.Equal(Vector3.Zero, Reconciler.PendingOffset);
        }

        public void Drain()
        {
            Runtime.Player.NudgeWorldPosition(Reconciler.TakeSmoothingStep(1f));
        }

        public void Dispose()
        {
            Runtime.Dispose();
            Server.Dispose();
        }

        private PlayerCommandFrame TickClient(float forward)
        {
            _stream.CaptureInput(new PlayerCommandFrame(
                new PlayerSessionId("mover"),
                0,
                PlayerModeSwitchIntent.None,
                new PlayerMoveIntent(forward, 0f),
                new PlayerLookIntent(0f, 0f, Vector3.UnitX),
                PrimaryUsePressed: false));
            PlayerCommandFrame sent = default;
            _stream.Advance(SimulationClock.FixedDeltaSeconds, this, (pair, command, deltaTime) =>
            {
                sent = command;
                pair.Runtime.AdvancePredictionTick(command.Sequence, deltaTime, command, Tuning);
                pair.Reconciler.RecordPrediction(command.Sequence, pair.Place, command.MoveIntent);
            });
            return sent;
        }
    }
}
