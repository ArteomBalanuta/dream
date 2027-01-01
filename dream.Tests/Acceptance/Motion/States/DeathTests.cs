using Xunit;
using static Dream.Tests.Acceptance.Motion.States.StateScenes;

namespace Dream.Tests.Acceptance.Motion.States;

/// <summary>
/// Death falls with weight. The numbers can only refuse a fall; whether it looks heavy the user judges: in the game
/// with the new figure (DREAM_NEW_FIGURE=1), let an enemy kill the player, standing and running, and watch whether the
/// body gives way, gathers speed, strikes the ground and lies still.
/// </summary>
public sealed class DeathTests
{
    [AcceptanceTheory("R165")]
    [InlineData(0f)]
    [InlineData(2.5f)]
    public Task R165_DeathFallsWithWeight(float speed) => Timed(() =>
    {
        string? verdict = StateMeasures.Death(Die(speed));
        Assert.True(verdict is null, $"dying at {speed} units/s: {verdict}");
    });
}
