using OpenTK.Mathematics;
using Xunit;
using Dream.Multiplayer.Protocol;
using Dream.Multiplayer.Sessions;
using Dream.Simulation.Players;
using Dream.Simulation.Runtime;
using Dream.Simulation.World;

namespace Dream.Tests.Simulation.Runtime;

// Which skill requests the server takes. The content holds eleven skills and all of them can be cast; a key
// that it does not hold is refused, before anything is spent.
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
    [InlineData("skill.whirlwind", false)]
    [InlineData("skill.leap-slam", true)]
    [InlineData("skill.ground-slam", false)]
    [InlineData("skill.dash-strike", false)]
    [InlineData("skill.multishot", false)]
    [InlineData("skill.falling-star", true)]
    [InlineData("skill.frost-nova", false)]
    [InlineData("skill.war-cry", false)]
    public void The_New_Skills_Are_Accepted(string key, bool needsPlace)
    {
        using WorldSessionRuntime runtime = Joined(out IAuthoritativePlayerTarget target);
        WaveIRuntimeKit.EnterCombat(runtime, A);
        Vector3? place = needsPlace ? target.Position + new Vector3(-3f, -0.5f, 0f) : null;

        AuthoritativeActionResult result =
            runtime.ProcessAuthoritativeAction(new PlayerActionMessage(A, 1, new SkillUseIntent(key, AimPoint: place)));

        Assert.True(result.Accepted, result.Rejection?.Reason);
        CastEventDelta cast = Assert.Single(runtime.ExportServerSnapshotEnvelope().CastEvents!);
        Assert.Equal((key, runtime.CurrentServerTick), (cast.SkillKey, cast.StartTick));
    }

    public static TheoryData<string?> UnknownKeys => new()
    {
        "skill.nonsense",
        "SKILL.WHIRLWIND",
        "Skill.War-Cry",
        "",
        null,
        new string('x', 100_000)
    };

    [Theory]
    [MemberData(nameof(UnknownKeys))]
    public void An_Unknown_Key_Is_Refused_And_Costs_Nothing(string? key)
    {
        using WorldSessionRuntime runtime = Joined(out IAuthoritativePlayerTarget target);
        WaveIRuntimeKit.EnterCombat(runtime, A);
        Assert.True(runtime.Sessions.TryGet(A, out ConnectedPlayer? player));
        ulong protectedThrough = player!.ProtectedThroughTick;
        Assert.True(protectedThrough > 0, "the seat must still have its join protection");

        AuthoritativeActionResult result = Use(runtime, key!);

        Assert.False(result.Accepted);
        // The words alone: the key is not echoed.
        Assert.Equal("Skill rejected: unknown skill.", result.Rejection?.Reason);
        Assert.Equal(target.Combatant.MaxMana, target.Combatant.CurrentMana);
        Assert.Equal(protectedThrough, player.ProtectedThroughTick);
        Assert.Null(runtime.ExportServerSnapshotEnvelope().CastEvents);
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
