using OpenTK.Mathematics;
using Xunit;
using Dream.Client.Replication;
using Dream.Client.World;
using Dream.Multiplayer.Sessions;
using Dream.Simulation.Players;
using Dream.Simulation.Runtime;
using Dream.Simulation.SkillContracts;
using Dream.Tests.Simulation.SkillMovement;
using Vector3 = OpenTK.Mathematics.Vector3;

namespace Dream.Tests.Client.World;

public class SkillMotionSessionTests
{
    private static readonly PlayerSimulationTuning Tuning = PlayerSimulationTuning.AuthoritativeDefault;
    private static readonly Vector3 Start = new(10.5f, 1.5f, 20.5f);

    [Fact]
    public void A_Mode_Change_Ends_The_Motion_On_Its_Command()
    {
        using ClientWorldSession runtime = CreateSettled();
        Vector3 before = runtime.Player.GetWorldPosition();
        Assert.Equal(SkillMotionRefusal.None, runtime.BeginSkillMotion(Dash(33)));
        for (ulong tick = 33; tick <= 37; tick++)
        {
            Tick(runtime, tick);
        }

        Assert.True(runtime.Player.SkillMotion.State.IsActive);

        // Command 38 is step 5, the take-off: a dash left before it never travels.
        Tick(runtime, 38, PlayerInteractionMode.Building);

        Assert.False(runtime.Player.SkillMotion.State.IsActive);
        Assert.False(runtime.Player.SkillMotion.HoldsMovementAt(39));
        for (ulong tick = 39; tick <= 60; tick++)
        {
            Tick(runtime, tick);
        }

        MotionRig.AssertAt(before, runtime.Player.GetWorldPosition(), 0.01f);
    }

    [Fact]
    public void Last_Mode_Request_Outlives_Old_Snapshots()
    {
        using ClientWorldSession runtime = CreateSettled();
        Assert.Null(runtime.LastModeRequest);

        Tick(runtime, 33, PlayerInteractionMode.Combat);
        Tick(runtime, 34);
        runtime.SetAuthoritativeInteractionMode(PlayerInteractionMode.Building);

        Assert.Equal(((ulong)33, PlayerInteractionMode.Combat), runtime.LastModeRequest);

        // Numbers start anew after a reconnect.
        Tick(runtime, 1);
        Assert.Null(runtime.LastModeRequest);
        Tick(runtime, 2, PlayerInteractionMode.Building);
        Assert.Equal(((ulong)2, PlayerInteractionMode.Building), runtime.LastModeRequest);
    }

    [Fact]
    public void No_Swing_While_Held()
    {
        using ClientWorldSession runtime = CreateSettled();
        Assert.Equal(SkillMotionRefusal.None, runtime.BeginSkillMotion(Dash(33)));
        List<ulong> swings = [];

        for (ulong tick = 33; tick <= 140; tick++)
        {
            if (Tick(runtime, tick, primaryUseHeld: true))
            {
                swings.Add(tick);
            }
        }

        int cadence = (int)MathF.Ceiling(
            runtime.Player.Combatant.DerivedStats.AttackIntervalSeconds / SimulationClock.FixedDeltaSeconds);
        // The hold runs to age 21, command 54.
        Assert.True(swings.Count >= 2, $"{swings.Count} swings");
        Assert.Equal((ulong)55, swings[0]);
        Assert.InRange((int)(swings[1] - swings[0]), cadence - 1, cadence + 1);
    }

    [Fact]
    public void Another_Number_Changes_Nothing()
    {
        using ClientWorldSession runtime = CreateSettled();
        Assert.Equal(SkillMotionRefusal.None, runtime.BeginSkillMotion(Dash(33)));
        ClientPredictionReconciler reconciler = new();
        ClientCorrectionApplier.ApplySnapshotToRuntime(
            runtime, Snapshot(runtime, runtime.Player.GetWorldPosition(), 32), runtime.LocalPlayerSessionId.Value, reconciler);
        for (ulong tick = 33; tick <= 44; tick++)
        {
            Tick(runtime, tick);
            reconciler.RecordPrediction(tick, runtime.Player.GetWorldPosition(), PlayerMoveIntent.None);
        }

        Vector3 place = runtime.Player.GetWorldPosition();
        runtime.EndSkillMotion(12);
        ClientCorrectionApplier.ApplySnapshotToRuntime(
            runtime, Snapshot(runtime, place, 44), runtime.LocalPlayerSessionId.Value, reconciler);

        Assert.True(runtime.Player.SkillMotion.State.IsActive);
        MotionRig.AssertAt(place, runtime.Player.GetWorldPosition());
        Assert.Equal(Vector3.Zero, reconciler.PendingOffset);

        runtime.EndSkillMotion(33);
        Assert.False(runtime.Player.SkillMotion.State.IsActive);
    }

    private static ClientWorldSession CreateSettled()
    {
        ClientWorldSession runtime = new(40, Start, new SceneEventHub());
        for (ulong tick = 1; tick <= 32; tick++)
        {
            Tick(runtime, tick);
        }

        return runtime;
    }

    private static SkillMotionStart Dash(ulong sequence) => new(MotionRig.Dash, sequence, Vector3.UnitX, Vector3.Zero);

    private static bool Tick(
        ClientWorldSession runtime,
        ulong sequence,
        PlayerInteractionMode? mode = null,
        bool primaryUseHeld = false)
    {
        PlayerCommandFrame command = PlayerCommandFrame.CreateIdle(runtime.LocalPlayerSessionId, sequence);
        if (mode.HasValue)
        {
            command = command with { RequestedMode = new PlayerModeSwitchIntent(mode.Value) };
        }

        return runtime.AdvancePredictionTick(sequence, SimulationClock.FixedDeltaSeconds, command, Tuning, primaryUseHeld);
    }

    private static Dream.Simulation.World.ServerSnapshotEnvelope Snapshot(
        ClientWorldSession runtime, Vector3 position, ulong acknowledged)
    {
        return Replication.SkillMotionReconciliationTests.Snapshot(runtime, position, acknowledged);
    }
}
