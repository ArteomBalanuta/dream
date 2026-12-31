using Xunit;
using Dream.Multiplayer.Protocol;
using Dream.Multiplayer.Sessions;
using Dream.Simulation.Players;
using Dream.Simulation.Runtime;

namespace Dream.Tests.Simulation.Runtime;

// Which skill requests the server takes. The content holds eleven skills; only the old three can be cast, and
// the others are refused as if unknown, before anything is spent.
public sealed class MeleeSwingSkillRequestTests
{
    private static readonly PlayerSessionId A = new("skill-request-a");

    private static WorldSessionRuntime Joined(out IAuthoritativePlayerTarget target)
    {
        WorldSessionRuntime runtime = WaveIRuntimeKit.CreateRuntime();
        runtime.AttachRemoteSession(A, "Alice");
        ulong tick = 0;
        WaveIRuntimeKit.Tick(runtime, ref tick, 10);
        target = WaveIRuntimeKit.Target(runtime, A.Value);
        return runtime;
    }

    private static AuthoritativeActionResult Use(WorldSessionRuntime runtime, string key)
        => runtime.ProcessAuthoritativeAction(new PlayerActionMessage(A, 1, new SkillUseIntent(key)));

    [Theory]
    [InlineData("skill.whirlwind")]
    [InlineData("skill.leap-slam")]
    [InlineData("skill.ground-slam")]
    [InlineData("skill.dash-strike")]
    [InlineData("skill.multishot")]
    [InlineData("skill.falling-star")]
    [InlineData("skill.frost-nova")]
    [InlineData("skill.war-cry")]
    public void The_New_Skills_Are_Refused_And_Cost_Nothing(string key)
    {
        foreach ((string asked, bool combat) in new[] { (key, true), (key, false), (key.ToUpperInvariant(), true) })
        {
            using WorldSessionRuntime runtime = Joined(out IAuthoritativePlayerTarget target);
            if (combat)
            {
                WaveIRuntimeKit.EnterCombat(runtime, A);
            }

            Assert.True(runtime.Sessions.TryGet(A, out ConnectedPlayer? player));
            ulong protectedThrough = player!.ProtectedThroughTick;
            Assert.True(protectedThrough > 0, "the seat must still have its join protection");
            Assert.Equal(target.Combatant.MaxMana, target.Combatant.CurrentMana);

            AuthoritativeActionResult result = Use(runtime, asked);

            Assert.False(result.Accepted, asked);
            Assert.Equal("Skill rejected: unknown skill.", result.Rejection?.Reason);
            Assert.Equal(target.Combatant.MaxMana, target.Combatant.CurrentMana);
            Assert.True(player.Cooldowns.IsReady(key, runtime.CurrentServerTick));
            Assert.Equal(protectedThrough, player.ProtectedThroughTick);
            Assert.Null(runtime.ExportServerSnapshotEnvelope().CastEvents);
        }
    }

    [Theory]
    [InlineData("skill.cleave")]
    [InlineData("skill.bolt")]
    [InlineData("skill.mend")]
    public void The_Old_Skills_Are_Accepted(string key)
    {
        using WorldSessionRuntime runtime = Joined(out IAuthoritativePlayerTarget target);
        WaveIRuntimeKit.EnterCombat(runtime, A);
        target.Combatant.Health.ApplyDamage(50);      // Mend has nothing to restore at full health

        AuthoritativeActionResult result = Use(runtime, key);

        Assert.True(result.Accepted, result.Rejection?.Reason);
        Assert.Single(runtime.ExportServerSnapshotEnvelope().CastEvents!);
    }
}
