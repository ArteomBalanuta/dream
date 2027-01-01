using Xunit;
using Dream.Multiplayer.Protocol;
using Dream.Multiplayer.Sessions;
using Dream.Simulation.Enemies;
using Dream.Simulation.Players;
using Dream.Simulation.Runtime;
using Dream.Simulation.World;

namespace Dream.Tests.Simulation.Runtime;

// Ticks on which casts of any of the eight run, and none starts or hits, allocate nothing. Starting one may: it
// answers a request.
public sealed class CastAllocationTests
{
    private static readonly PlayerSessionId A = new("cast-alloc-a");
    private static readonly PlayerSessionId B = new("cast-alloc-b");

    [Fact]
    public void Running_Casts_Allocate_Nothing()
    {
        using StrikeRig strikes = new(A, B);
        CastRig rig = strikes.Rig;
        WorldSessionRuntime runtime = rig.Runtime;
        IAuthoritativePlayerTarget other = rig.Target(B);
        // Something to strike in front of each seat; the other one stands 10 m aside.
        EnemyActor[] wolves = [strikes.Enemy(2f), strikes.Enemy(4f), strikes.Enemy(2f, aside: 10f)];
        ulong now = rig.Now;
        ulong sequence = 0;

        // Before each round the casters are put back where they began.
        OpenTK.Mathematics.Vector3 homeA = rig.Target(A).Position;
        OpenTK.Mathematics.Vector3 homeB = other.Position;

        void Start(PlayerActionMessage request)
        {
            AuthoritativeActionResult result = runtime.ProcessAuthoritativeAction(request);
            Assert.True(result.Accepted, result.Rejection?.Reason);
        }

        int Health()
        {
            // The players too: a wolf bites whoever dashes through it.
            int total = rig.Target(A).CurrentHealth() + other.CurrentHealth();
            foreach (EnemyActor wolf in wolves)
            {
                total += wolf.Combatant.Health.CurrentHealth;
            }

            return total;
        }

        // One cycle: all eight, a pair at a time, with the shout first so that a strengthening runs under the
        // rest. Returns what the ticks without a hit allocated; the ticks that start a cast are outside.
        int hits = 0;
        long Cycle()
        {
            long bytes = 0;
            foreach ((string first, string second) in new[]
            {
                ("skill.war-cry", "skill.leap-slam"),
                ("skill.dash-strike", "skill.whirlwind"),
                ("skill.ground-slam", "skill.multishot"),
                ("skill.falling-star", "skill.frost-nova")
            })
            {
                rig.Target(A).SetWorldPosition(homeA);
                other.SetWorldPosition(homeB);
                foreach (PlayerSessionId session in new[] { A, B })
                {
                    rig.Seat(session).Cooldowns.Clear();
                    rig.Target(session).Combatant.RestoreMana(rig.Target(session).Combatant.MaxMana);
                }

                Start(new PlayerActionMessage(A, ++sequence, new SkillUseIntent("skill.cleave")));
                Start(rig.Request(A, ++sequence, first));
                Start(rig.Request(B, sequence, second));
                runtime.ExportServerSnapshotEnvelope();

                for (int i = 0; i < 80; i++)
                {
                    int health = Health();
                    long before = GC.GetAllocatedBytesForCurrentThread();
                    runtime.AdvanceAuthoritativeTick(
                        ++now, SimulationClock.FixedDeltaSeconds, default(PlayerCommandFrame),
                        PlayerSimulationTuning.AuthoritativeDefault);
                    long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                    if (Health() == health)
                    {
                        bytes += allocated;
                    }
                    else
                    {
                        hits++;
                    }
                }

                Assert.Null(runtime.CaptureRunningCasts());
            }

            Assert.NotNull(runtime.CaptureStrengthenings());
            return bytes;
        }

        for (int i = 0; i < 5; i++)
        {
            Cycle();
        }

        Assert.True(hits > 0, "no cast hit anything");

        // The cleanest cycle is the steady state: tiering only ever adds to one (see AllocationAssert).
        long best = long.MaxValue;
        for (int i = 0; i < 20 && best > 0; i++)
        {
            best = Math.Min(best, Cycle());
        }

        Assert.Equal(0, best);
    }
}
