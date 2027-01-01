using Xunit;
using Dream.Multiplayer.Protocol;
using Dream.Multiplayer.Sessions;
using Dream.Simulation.Players;
using Dream.Simulation.Runtime;
using Dream.Simulation.World;

namespace Dream.Tests.Simulation.Runtime;

// Ticks on which casts run, and none starts or hits, allocate nothing. Starting one may: it answers a request.
public sealed class CastAllocationTests
{
    private static readonly PlayerSessionId A = new("cast-alloc-a");
    private static readonly PlayerSessionId B = new("cast-alloc-b");

    [Fact]
    public void Running_Casts_Allocate_Nothing()
    {
        using CastRig rig = new(A, B);
        WorldSessionRuntime runtime = rig.Runtime;
        IAuthoritativePlayerTarget other = rig.Target(B);
        other.SetWorldPosition(other.Position + new OpenTK.Mathematics.Vector3(0f, 0f, 10f));
        ulong now = rig.Now;
        ulong sequence = 0;

        // Each cycle the casters are put back where they began.
        OpenTK.Mathematics.Vector3 homeA = rig.Target(A).Position;
        OpenTK.Mathematics.Vector3 homeB = other.Position;

        void Start(PlayerActionMessage request)
        {
            AuthoritativeActionResult result = runtime.ProcessAuthoritativeAction(request);
            Assert.True(result.Accepted, result.Rejection?.Reason);
        }

        // One cycle: a Cleave and a Dash Strike of one seat, a Leap Slam of the other. Returns what its ticks
        // allocated.
        long Cycle()
        {
            rig.Target(A).SetWorldPosition(homeA);
            other.SetWorldPosition(homeB);
            foreach (PlayerSessionId session in new[] { A, B })
            {
                rig.Seat(session).Cooldowns.Clear();
                rig.Target(session).Combatant.RestoreMana(rig.Target(session).Combatant.MaxMana);
            }

            Start(new PlayerActionMessage(A, ++sequence, new SkillUseIntent("skill.cleave")));
            Start(rig.Request(A, ++sequence, CastRig.Dash));
            Start(rig.Request(B, sequence, CastRig.Leap));
            runtime.ExportServerSnapshotEnvelope();

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 80; i++)
            {
                runtime.AdvanceAuthoritativeTick(
                    ++now, SimulationClock.FixedDeltaSeconds, default(PlayerCommandFrame),
                    PlayerSimulationTuning.AuthoritativeDefault);
            }

            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.Null(runtime.CaptureRunningCasts());
            return bytes;
        }

        for (int i = 0; i < 5; i++)
        {
            Cycle();
        }

        // The cleanest cycle is the steady state: tiering only ever adds to one (see AllocationAssert).
        long best = long.MaxValue;
        for (int i = 0; i < 20 && best > 0; i++)
        {
            best = Math.Min(best, Cycle());
        }

        Assert.Equal(0, best);
    }
}
