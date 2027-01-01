using Dream.Simulation.SkillContracts;
using Xunit;
using Vector3 = OpenTK.Mathematics.Vector3;
using static Dream.Tests.Simulation.SkillMovement.MotionRig;

namespace Dream.Tests.Simulation.SkillMovement;

public sealed class DashMotionTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Covers_Five_Metres_In_Sixteen_Steps(bool fromASprint)
    {
        using MotionRig rig = new();
        if (fromASprint)
        {
            rig.Tick(count: 48, forward: 1f, sprint: true);
        }

        // Only the horizontal part of the aim counts, and its length does not.
        Assert.Equal(SkillMotionRefusal.None, rig.Begin(Dash, aim: new Vector3(3f, 7f, 0f)));
        rig.Tick(count: 5, forward: 1f, sprint: fromASprint);
        Assert.False(rig.Motion.State.IsTravelling);
        rig.Tick(forward: 1f);
        Assert.Equal(5, rig.Motion.State.Step);
        Assert.True(rig.Motion.State.IsTravelling);
        Vector3 takeOff = rig.Position;

        for (int step = 6; step <= 21; step++)
        {
            rig.Tick(forward: 1f);
            Vector3 expected = takeOff + new Vector3(0.3125f * (step - 5), 0f, 0f);
            AssertAt(expected, rig.Position);
            AssertAt(expected - new Vector3(0.3125f, 0f, 0f), rig.Motion.State.LastStepFrom);
            AssertAt(expected, rig.Motion.State.LastStepTo);
            Assert.Equal(step < 21, rig.Motion.State.IsTravelling);
        }

        AssertAt(takeOff + new Vector3(5f, 0f, 0f), rig.Position);
        Assert.False(rig.Motion.State.IsActive);
        Assert.Equal(Vector3.Zero, rig.Velocity);
        Assert.True(rig.HasContacts);
        Assert.Equal(0.1f, rig.CcdThreshold);
    }

    [Fact]
    public void A_Push_On_The_Way_Is_Gone_At_The_End()
    {
        using MotionRig rig = new();
        rig.Begin(Dash);
        rig.Tick(count: 6);
        Vector3 takeOff = rig.Position;
        rig.Tick(count: 5);

        rig.Player.NudgeWorldPosition(new Vector3(-0.4f, 0f, 0.5f));
        rig.Tick(count: 11);

        AssertAt(takeOff + new Vector3(5f, 0f, 0f), rig.Position);
    }
}
