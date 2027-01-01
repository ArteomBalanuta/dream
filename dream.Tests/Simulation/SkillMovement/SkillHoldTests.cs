using Dream.Simulation.SkillContracts;
using Xunit;
using Vector2 = OpenTK.Mathematics.Vector2;
using Vector3 = OpenTK.Mathematics.Vector3;
using static Dream.Tests.Simulation.SkillMovement.MotionRig;

namespace Dream.Tests.Simulation.SkillMovement;

public sealed class SkillHoldTests
{
    [Fact]
    public void Nobody_Walks_Turns_Or_Jumps_Until_The_Hold_Ends()
    {
        using MotionRig rig = new();
        Vector3 start = rig.Position;
        ulong first = rig.NextSequence;
        rig.Begin(Stand, aim: Vector3.UnitZ);
        Assert.Equal(1f, rig.Seat.Facing.Z, 3);

        // Steps 0 to 20.
        for (int step = 0; step <= 20; step++)
        {
            rig.Player.SetFacing(-Vector3.UnitX);
            rig.Player.ApplyImmediateLook(new Vector2(50f, 0f), 2.5f, allowLook: true);
            rig.Tick(forward: 1f, jump: step % 2 == 0, facing: step % 3 == 0 ? null : Vector3.UnitX);
            AssertAt(start, rig.Position);
            Assert.Equal(1f, rig.Seat.Facing.Z, 3);
        }

        Assert.False(rig.Motion.State.IsActive);
        rig.Tick(forward: 1f, jump: true, facing: Vector3.UnitX);

        Assert.Equal(1f, rig.Seat.Facing.X, 3);
        Assert.True(rig.Velocity.Y > 1f);
        Assert.True(rig.Velocity.X > 0f);
        Assert.False(rig.Motion.HoldsMovementAt(first - 1));
        Assert.True(rig.Motion.HoldsMovementAt(first));
        Assert.True(rig.Motion.HoldsMovementAt(first + 20));
        Assert.True(rig.Motion.HoldsJumpAt(first + 20));
        Assert.False(rig.Motion.HoldsMovementAt(first + 21));
        Assert.False(rig.Motion.HoldsJumpAt(first + 21));
    }

    [Fact]
    public void A_Free_Motion_Walks_And_Turns_But_Does_Not_Jump()
    {
        using MotionRig rig = new();
        Vector3 start = rig.Position;
        ulong first = rig.NextSequence;
        rig.Begin(Free);

        rig.Tick(count: 20, forward: 1f, jump: true, facing: Vector3.UnitZ);

        Assert.True(rig.Motion.State.IsActive);
        Assert.True(rig.Position.Z > start.Z + 0.3f);
        Assert.Equal(start.Y, rig.Position.Y, 2);
        Assert.False(rig.Motion.HoldsMovementAt(first));
        Assert.True(rig.Motion.HoldsJumpAt(first));
    }

    [Fact]
    public void Begin_Answers_Each_Refusal()
    {
        using MotionRig rig = new();
        Assert.Equal(SkillMotionRefusal.Invalid, rig.Begin(Dash with { Distance = 100f }));
        Assert.Equal(SkillMotionRefusal.Invalid, rig.Begin(Dash, aim: new Vector3(float.NaN, 0f, 0f)));
        Assert.Equal(SkillMotionRefusal.Invalid, rig.Begin(Leap, leapPlace: new Vector3(0f, float.PositiveInfinity, 0f)));
        Assert.False(rig.Motion.State.IsActive);

        Assert.Equal(SkillMotionRefusal.None, rig.Begin(Stand));
        Assert.Equal(SkillMotionRefusal.Busy, rig.Begin(Dash));
        rig.Tick(count: 20);
        Assert.Equal(SkillMotionRefusal.Busy, rig.Begin(Dash));
        rig.Tick();
        Assert.Equal(SkillMotionRefusal.None, rig.Begin(Dash));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_Flying_Or_Frozen_Body_Does_Not_Leap_Or_Dash(bool noclip)
    {
        using MotionRig rig = new();
        rig.Tick(noclip: noclip, freeze: !noclip);

        Assert.Equal(SkillMotionRefusal.Flying, rig.Begin(Dash));
        Assert.Equal(SkillMotionRefusal.Flying, rig.Begin(Leap));
        Assert.Equal(SkillMotionRefusal.None, rig.Begin(Stand));
        Assert.Equal(SkillMotionRefusal.None, rig.Begin(Free));
        Assert.False(rig.Motion.State.IsActive);
    }
}
