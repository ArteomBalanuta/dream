using Xunit;
using static Dream.Tests.Acceptance.Motion.States.StateScenes;

namespace Dream.Tests.Acceptance.Motion.States;

/// <summary>The jump: its four parts, and the legs drawn up in the air. How it is made is not asked.</summary>
public sealed class JumpTests
{
    [AcceptanceFact("R160")]
    public Task R160_AJumpCrouchesRisesFallsAndLands() => Timed(() =>
    {
        (var before, var air, var landing) = Jump(speed: 0f);

        // The take-off is over before the apex at half a second; input does not announce a jump, so it is in the air.
        Holds(StateMeasures.TakeOff(before, [.. air.Where(f => f.Time <= .3f).Select(f => f.Figure)]));
        var rise = air.First(f => f.Time >= .3f);
        var fall = air.First(f => f.Time >= .75f);
        Holds(StateMeasures.RiseAndFall(rise.Figure, rise.Body, fall.Figure, fall.Body));
        Holds(StateMeasures.Landing(before, landing));
    });

    [AcceptanceTheory("R063")]
    [InlineData(0f)]
    [InlineData(2.5f)]
    public Task R063_TheLegsAreTuckedInTheAir(float speed) => Timed(() =>
    {
        // The standing figure is the measure, also for the running jump.
        (_, _, var standing) = Settled(0f);
        (_, var air, _) = Jump(speed);
        var verdict = StateMeasures.Tuck(standing, [.. air.Where(f => f.Time is >= .25f and <= .8f).Select(f => f.Figure)]);
        Assert.True(verdict is null, $"at {speed} units/s: {verdict}");
    });
}
