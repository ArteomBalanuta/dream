using Dream.Simulation.SkillContracts;
using Xunit;
using Vector3 = OpenTK.Mathematics.Vector3;
using static Dream.Tests.Simulation.SkillMovement.MotionRig;

namespace Dream.Tests.Simulation.SkillMovement;

public sealed class LeapMotionTests
{
    [Theory]
    [InlineData(7f, 0f)]
    [InlineData(1f, 0f)]
    [InlineData(0f, 0f)]
    [InlineData(4f, 1f)]
    public void Arrives_On_Its_Step(float ahead, float up)
    {
        using MotionRig rig = new();
        Vector3 start = rig.Position;
        Vector3 place = start + new Vector3(ahead, up, 0f);
        Assert.Equal(SkillMotionRefusal.None, rig.Begin(Leap, leapPlace: place));

        float highest = start.Y;
        for (int step = 0; step <= 49; step++)
        {
            rig.Tick();
            highest = MathF.Max(highest, rig.Position.Y);
        }

        Assert.True(rig.Motion.State.IsTravelling);
        AssertAt(place, rig.Motion.State.Destination);
        Assert.True((rig.Position - place).Length > 0.001f);

        rig.Tick();

        AssertAt(place, rig.Position);
        Assert.False(rig.Motion.State.IsActive);
        Assert.False(rig.Motion.State.IsTravelling);
        Assert.Equal(Vector3.Zero, rig.Velocity);
        Assert.True(rig.HasContacts);
        if (up == 0f)
        {
            // A free throw of 40 ticks rises 4.9 * T * T / 4.
            Assert.InRange(highest - start.Y, 0.45f, 0.5f);
        }
    }

    [Fact]
    public void CheckLeap_Measures_From_The_Own_Place()
    {
        using MotionRig rig = new();
        Vector3 ground = rig.Position + new Vector3(6f, -0.5f, 0f);

        LandingResult near = rig.Player.CheckLeap(ground, range: 7f);
        LandingResult far = rig.Player.CheckLeap(ground + new Vector3(6f, 0f, 0f), range: 7f);

        Assert.Equal(LandingProblem.None, near.Problem);
        AssertAt(ground + new Vector3(0f, 0.5f, 0f), near.Place);
        Assert.Equal(LandingProblem.OutOfRange, far.Problem);
    }
}
