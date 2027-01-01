using OpenTK.Mathematics;
using Xunit;
using Dream.Multiplayer.Protocol;
using Dream.Multiplayer.Sessions;
using Dream.Simulation.Persistence;
using Dream.Simulation.Players;
using Dream.Simulation.Runtime;
using Dream.Simulation.SkillContracts;
using Dream.Simulation.World;
using Dream.Server.Persistence;
using Dream.Tests.Server.Persistence;

namespace Dream.Tests.Simulation.Runtime;

// While a leap or a dash carries a player, what is saved is the place it took off from.
public sealed class CastSavedPositionTests
{
    private static readonly PlayerSessionId A = new("saved-a");
    private static readonly PlayerSessionId B = new("saved-b");

    public enum Early { LeftCombat, Death, Teleport }

    public enum Save { Leave, PeriodicCheckpoint }

    private static Vector3 Saved(WorldSessionRuntime runtime, PlayerSessionId session)
    {
        Assert.True(((IRuntimePersistenceHost)runtime).TryGetPlayerCheckpointState(
            session, out Vector3 position, out _, out _, out _));
        return position;
    }

    private static void Near(Vector3 expected, Vector3 actual)
        => Assert.True((expected - actual).Length < 0.05f, $"expected {expected}, got {actual}");

    // Ticks until the way has carried the body more than a metre; gives the place it left.
    private static Vector3 IntoTheAir(CastRig rig, PlayerSessionId session, string key)
    {
        Player body = rig.Body(session);
        Vector3 takeOff = body.GetWorldPosition();
        Assert.True(Assert.Single(rig.Send(rig.Request(session, 1, key))).Accepted);
        for (int i = 0; i < 100 && (body.GetWorldPosition() - takeOff).Length <= 1f; i++)
        {
            rig.Tick(1);
        }

        Assert.True((body.GetWorldPosition() - takeOff).Length > 1f, "the body never left its place");
        Assert.True(body.SkillMotion.State.IsTravelling);
        return takeOff;
    }

    [Theory]
    [InlineData(CastRig.Dash, false)]
    [InlineData(CastRig.Dash, true)]
    [InlineData(CastRig.Leap, false)]
    [InlineData(CastRig.Leap, true)]
    public void The_Checkpoint_Keeps_The_Take_Off(string key, bool secondary)
    {
        using CastRig rig = new(A, B);
        PlayerSessionId session = secondary ? B : A;
        Player body = rig.Body(session);
        Vector3 takeOff = body.GetWorldPosition();
        Near(takeOff, Saved(rig.Runtime, session));
        Assert.True(Assert.Single(rig.Send(rig.Request(session, 1, key))).Accepted);

        int carried = 0;
        for (int i = 0; i < 100; i++)
        {
            Vector3 present = rig.Target(session).Position;
            bool travelling = body.SkillMotion.State.IsTravelling;
            Near(travelling ? takeOff : present, Saved(rig.Runtime, session));
            carried += travelling && (present - takeOff).Length > 1f ? 1 : 0;
            rig.Tick(1);
        }

        Assert.True(carried > 0, "the body was never carried away from its place");
        Assert.False(body.SkillMotion.State.IsTravelling);
        Assert.True((rig.Target(session).Position - takeOff).Length > 2f);
        Near(rig.Target(session).Position, Saved(rig.Runtime, session));
    }

    [Theory]
    [InlineData(CastRig.Dash, Early.LeftCombat, false)]
    [InlineData(CastRig.Dash, Early.LeftCombat, true)]
    [InlineData(CastRig.Leap, Early.LeftCombat, false)]
    [InlineData(CastRig.Leap, Early.LeftCombat, true)]
    [InlineData(CastRig.Dash, Early.Death, false)]
    [InlineData(CastRig.Leap, Early.Death, true)]
    [InlineData(CastRig.Dash, Early.Teleport, true)]
    [InlineData(CastRig.Leap, Early.Teleport, false)]
    public void An_Early_End_Keeps_The_Take_Off_Only_While_The_Way_Goes_On(string key, Early cause, bool secondary)
    {
        using CastRig rig = new(A, B);
        PlayerSessionId session = secondary ? B : A;
        Player body = rig.Body(session);
        Vector3 takeOff = IntoTheAir(rig, session, key);

        switch (cause)
        {
            case Early.LeftCombat:
                rig.Tick([CastRig.Command(session, 50) with
                {
                    RequestedMode = new PlayerModeSwitchIntent(PlayerInteractionMode.Building)
                }]);
                Assert.Null(rig.Runtime.CaptureRunningCasts());
                Assert.True(body.SkillMotion.State.IsTravelling);
                for (int i = 0; i < 100 && body.SkillMotion.State.IsTravelling; i++)
                {
                    Near(takeOff, Saved(rig.Runtime, session));
                    rig.Tick(1);
                }

                Assert.False(body.SkillMotion.State.IsTravelling);
                break;
            case Early.Death:
                WaveIRuntimeKit.Kill(rig.Runtime, session.Value);
                rig.Tick(1);
                Assert.False(body.SkillMotion.State.IsTravelling);
                break;
            default:
                Vector3 there = takeOff + new Vector3(0f, 0f, 4f);
                rig.Target(session).SetWorldPosition(there);
                Near(there, Saved(rig.Runtime, session));
                break;
        }

        Assert.True((rig.Target(session).Position - takeOff).Length > 0.5f);
        Near(rig.Target(session).Position, Saved(rig.Runtime, session));
    }

    [Theory]
    [InlineData(CastRig.Leap, Save.Leave, false)]
    [InlineData(CastRig.Dash, Save.Leave, true)]
    [InlineData(CastRig.Leap, Save.PeriodicCheckpoint, true)]
    [InlineData(CastRig.Dash, Save.PeriodicCheckpoint, false)]
    public void A_New_Runtime_Loads_The_Take_Off(string key, Save save, bool secondary)
    {
        using PersistenceTestDatabase database = new();
        PlayerSessionId session = secondary ? B : A;
        string name = secondary ? "Bob" : "Alice";
        Vector3 takeOff;
        using (RuntimeAuthoritativeSessionHost host = Start(database, out WorldSessionRuntime runtime))
        {
            ulong tick = 0;
            ulong received = 0;

            void Tick(PlayerCommandFrame[] commands, params PlayerActionMessage[] actions)
                => host.AdvanceTick(
                    ++tick,
                    SimulationClock.FixedDeltaSeconds,
                    commands,
                    [.. actions.Select(message => new QueuedPlayerAction(++received, message.SessionId, message))],
                    PlayerSimulationTuning.AuthoritativeDefault);

            for (int i = 0; i < 10; i++)
            {
                Tick([]);
            }

            Tick([CastRig.Command(A, 1, combat: true), CastRig.Command(B, 1, combat: true)]);

            IAuthoritativePlayerTarget target = WaveIRuntimeKit.Target(runtime, session.Value);
            takeOff = target.Position;
            Vector3 west = new(-1f, 0f, 0f);
            Vector3? aim = key == CastRig.Leap ? takeOff - new Vector3(0f, 0.5f, 0f) + (west * 3f) : null;
            Tick([], new PlayerActionMessage(session, 1, new SkillUseIntent(key, west, aim, null)));
            for (int i = 0; i < 100 && (target.Position - takeOff).Length <= 1f; i++)
            {
                Tick([]);
            }

            Assert.True((target.Position - takeOff).Length > 1f, "the body never left its place");

            if (save == Save.Leave)
            {
                runtime.DetachRemoteSession(session);
            }
            else
            {
                // A crash follows: nothing is written after this checkpoint.
                runtime.PersistCheckpoint();
            }

            runtime.WriteCheckpointOnDispose = false;
        }

        PersistedPlayerWorldState? row = new SqliteWorldPersistenceRepository(database.Schema).TryGetPlayerWorldState(name);
        Assert.NotNull(row);
        Near(takeOff, row.Value.Position);

        using RuntimeAuthoritativeSessionHost again = Start(database, out WorldSessionRuntime restarted);
        Near(takeOff, WaveIRuntimeKit.Target(restarted, session.Value).Position);
        restarted.WriteCheckpointOnDispose = false;
    }

    // A host over the database with both players joined; the first holds the primary seat.
    private static RuntimeAuthoritativeSessionHost Start(PersistenceTestDatabase database, out WorldSessionRuntime runtime)
    {
        runtime = new WorldSessionRuntime(
            WorldDefaults.StartupFloorSize,
            WaveIRuntimeKit.FarStart,
            new SceneEventHub(),
            playerProfiles: new SqlitePlayerProfileRepository(database.Schema),
            worldPersistence: new SqliteWorldPersistenceRepository(database.Schema));
        RuntimeAuthoritativeSessionHost host = new(runtime);
        host.JoinSession(A.Value, "Alice");
        host.JoinSession(B.Value, "Bob");
        return host;
    }
}
