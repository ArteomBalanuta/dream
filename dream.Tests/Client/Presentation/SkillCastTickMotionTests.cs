using Dream.Client.Presentation;
using Dream.Tests.Utilities;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Client.Presentation;

// TickInterpolationBuffer.TryReadMotion: how the buffered body moves at a render tick.
public sealed class SkillCastTickMotionTests
{
    [Fact]
    public void BelowTwoSamples_ThereIsNoMotion_AndFromTwoThereIs()
    {
        TickInterpolationBuffer buffer = new();
        Assert.False(buffer.TryReadMotion(100, out _));
        buffer.AddSample(100, Vector3.Zero, Vector3.UnitZ);
        Assert.False(buffer.TryReadMotion(100, out _));
        buffer.AddSample(104, new Vector3(1f, 0f, 0f), Vector3.UnitZ);
        Assert.True(buffer.TryReadMotion(102, out _));
    }

    [Fact]
    public void BetweenTwoSamples_TheVelocityIsThatOfTheSpan_InUnitsPerSecond()
    {
        TickInterpolationBuffer buffer = Buffer((100, 0f), (108, 1f));

        Assert.True(buffer.TryReadMotion(104, out TickMotion motion));

        // One unit in 8 ticks of 1/64 s.
        Assert.Equal(8f, motion.Velocity.X, 4);
        Assert.Equal(0f, motion.Velocity.Z, 4);
        Assert.True(motion.StillMovingAtNewest);
        Assert.False(motion.RunDry);
    }

    [Fact]
    public void AtASample_TheVelocityIsTheMeanOfTheSpansOnBothSides()
    {
        TickInterpolationBuffer buffer = Buffer((100, 0f), (108, 1f), (116, 4f));

        Assert.True(buffer.TryReadMotion(108, out TickMotion motion));

        Assert.Equal(16f, motion.Velocity.X, 4);
    }

    [Fact]
    public void PastTheNewestSample_TheBodyStandsWhereItIsDrawn_AndTheBufferHasRunDry()
    {
        TickInterpolationBuffer buffer = Buffer((100, 0f), (108, 1f));

        Assert.True(buffer.TryReadMotion(120, out TickMotion motion));

        Assert.Equal(Vector3.Zero, motion.Velocity);
        Assert.True(motion.RunDry);
        Assert.True(motion.StillMovingAtNewest);
    }

    [Fact]
    public void WhenTheNewestSampleHasNotMoved_TheBodyNoLongerMoves()
    {
        TickInterpolationBuffer buffer = Buffer((100, 0f), (108, 1f), (116, 1f));

        Assert.True(buffer.TryReadMotion(104, out TickMotion motion));

        Assert.False(motion.StillMovingAtNewest);
        Assert.Equal(8f, motion.Velocity.X, 4);
    }

    [Fact]
    public void ReadingTheMotion_LeavesSamplingAsItWas_AndAllocatesNothing()
    {
        TickInterpolationBuffer buffer = Buffer((100, 0f), (108, 1f), (116, 4f));
        Assert.True(buffer.TrySample(110, out InterpolatedActorPose before));
        bool read = false;

        AllocationAssert.AtMost(0, () => read = buffer.TryReadMotion(110, out _));

        Assert.True(read);
        Assert.Equal(3, buffer.Count);
        Assert.True(buffer.TrySample(110, out InterpolatedActorPose after));
        Assert.Equal(before, after);
    }

    private static TickInterpolationBuffer Buffer(params (ulong Tick, float X)[] samples)
    {
        TickInterpolationBuffer buffer = new();
        foreach ((ulong tick, float x) in samples)
        {
            buffer.AddSample(tick, new Vector3(x, 0f, 0f), Vector3.UnitZ);
        }

        return buffer;
    }
}
