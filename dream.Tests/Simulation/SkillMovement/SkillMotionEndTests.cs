using Dream.Simulation.SkillContracts;
using Xunit;
using Vector3 = OpenTK.Mathematics.Vector3;
using static Dream.Tests.Simulation.SkillMovement.MotionRig;

namespace Dream.Tests.Simulation.SkillMovement;

public sealed class SkillMotionEndTests
{
    public enum Way { Died, Refused, Cleared, Noclip, Freeze, Teleport, SeatReset, Dispose }

    // Ticks run before the end: in the hold, with the take-off step done, and in the air.
    public static TheoryData<Way, int> Ends()
    {
        TheoryData<Way, int> data = [];
        foreach (Way way in Enum.GetValues<Way>())
        {
            data.Add(way, 2);
            data.Add(way, 11);
            data.Add(way, 25);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Ends))]
    public void Every_End_Restores_The_Body(Way way, int ticks)
    {
        using MotionRig rig = new();
        ulong first = rig.NextSequence;
        rig.Begin(Leap);
        rig.Tick(count: ticks);
        Assert.Equal(ticks > 11, !rig.HasContacts);
        Assert.Equal(ticks > 11 ? 0f : 0.1f, rig.CcdThreshold);

        switch (way)
        {
            case Way.Died: rig.Motion.End(SkillMotionEnd.Died); break;
            case Way.Refused: rig.Motion.End(SkillMotionEnd.Refused); break;
            case Way.Cleared: rig.Motion.End(SkillMotionEnd.Cleared); break;
            case Way.Noclip: rig.Tick(noclip: true); break;
            case Way.Freeze: rig.Tick(freeze: true); break;
            case Way.Teleport: rig.Player.SetWorldPosition(rig.Position); break;
            case Way.SeatReset: rig.Player.ResetSeatState(); break;
            case Way.Dispose: rig.Player.Dispose(); break;
        }

        Assert.False(rig.Motion.State.IsActive);
        Assert.False(rig.Motion.State.IsTravelling);
        Assert.False(rig.Motion.HoldsMovementAt(first));
        // Noclip flies without contacts itself.
        Assert.Equal(way != Way.Noclip, rig.HasContacts);
        Assert.Equal(0.1f, rig.CcdThreshold);
        Assert.Equal(0f, rig.Velocity.X);
        Assert.Equal(0f, rig.Velocity.Z);
        if (way == Way.Noclip)
        {
            rig.Tick();
            rig.Tick(noclip: true);
            Assert.True(rig.HasContacts);
        }
    }

    [Theory]
    [InlineData(5, false)]
    [InlineData(6, true)]
    [InlineData(7, true)]
    public void Leaving_Combat_Mode_Around_The_Take_Off(int ticks, bool travels)
    {
        using MotionRig rig = new();
        Vector3 start = rig.Position;
        ulong first = rig.NextSequence;
        rig.Begin(Dash);
        rig.Tick(count: ticks);

        rig.Motion.End(SkillMotionEnd.CombatLeft);
        Assert.Equal(travels, rig.Motion.State.IsActive);
        Assert.False(rig.Motion.HoldsMovementAt(first + 8));
        Assert.False(rig.Motion.HoldsJumpAt(first + 8));
        rig.Tick(count: 22 - ticks);

        AssertAt(travels ? start + new Vector3(5f, 0f, 0f) : start, rig.Position);
        Assert.False(rig.Motion.State.IsActive);
        Assert.True(rig.HasContacts);
        Assert.Equal(0.1f, rig.CcdThreshold);
    }

    [Fact]
    public void A_Travelling_Body_Rests_At_Its_Take_Off()
    {
        using MotionRig rig = new();
        Vector3 start = rig.Position;
        Vector3 elsewhere = new(1f, 2f, 3f);
        rig.Begin(Dash);
        Assert.Equal(elsewhere, rig.Motion.RestPosition(elsewhere));
        rig.Tick(count: 12);

        AssertAt(start, rig.Motion.RestPosition(rig.Position));
        rig.Tick(count: 10);
        Assert.Equal(elsewhere, rig.Motion.RestPosition(elsewhere));
    }

    [Fact]
    public void A_Refusal_Is_Handed_Out_Once()
    {
        using MotionRig rig = new();
        ulong first = rig.NextSequence;
        rig.Begin(Dash);
        rig.Tick(count: 3);

        rig.Player.BodyMotion.Refuse(first + 100);
        Assert.True(rig.Motion.State.IsActive);
        Assert.True(rig.Player.BodyMotion.TakeRefusal(out ulong other));
        Assert.Equal(first + 100, other);

        rig.Player.BodyMotion.Refuse(first);
        Assert.False(rig.Motion.State.IsActive);
        Assert.True(rig.Player.BodyMotion.TakeRefusal(out ulong own));
        Assert.Equal(first, own);
        Assert.False(rig.Player.BodyMotion.TakeRefusal(out _));
    }
}
