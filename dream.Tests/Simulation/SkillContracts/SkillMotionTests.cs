using Dream.Simulation.SkillContracts;
using Dream.Tests.Utilities;
using Vector3 = OpenTK.Mathematics.Vector3;
using Xunit;

namespace Dream.Tests.Simulation.SkillContracts;

public sealed class SkillMotionTests
{
    private static SkillMotionSpec Leap => new(SkillMotionKind.Leap, 50, 10, 40, 50, 7f);
    private static SkillMotionSpec Dash => new(SkillMotionKind.Dash, 21, 5, 11, 21, 5f);
    private static SkillMotionSpec Stand => new(SkillMotionKind.Stand, 20, 0, 0, 0, 0f);
    private static SkillMotionSpec Free => new(SkillMotionKind.Free, 52, 0, 0, 0, 0f);

    [Fact]
    public void The_Motions_Of_The_Eight_Are_Valid()
    {
        SkillMotionSpec[] eight =
        [
            Free,                                                   // Whirlwind
            Leap,                                                   // Leap Slam
            Stand,                                                  // Ground Slam
            Dash,                                                   // Dash Strike
            new(SkillMotionKind.Stand, 14, 0, 0, 0, 0f),            // Multishot
            new(SkillMotionKind.Stand, 32, 0, 0, 0, 0f),            // Falling Star
            new(SkillMotionKind.Stand, 14, 0, 0, 0, 0f),            // Frost Nova
            new(SkillMotionKind.Stand, 14, 0, 0, 0, 0f),            // War Cry
        ];

        Assert.All(eight, spec => Assert.True(spec.IsValid, spec.ToString()));
    }

    [Fact]
    public void Each_Broken_Condition_Is_Refused()
    {
        SkillMotionSpec[] broken =
        [
            Stand with { Kind = (SkillMotionKind)4 },
            Stand with { Kind = (SkillMotionKind)(-1) },
            Stand with { HoldUntilTick = -1 },
            Stand with { MoveStartTick = 1 },
            Stand with { SettleTick = 1 },
            Stand with { MoveEndTick = 1 },
            Stand with { Distance = 1f },
            Free with { Distance = -1f },
            Free with { MoveEndTick = 1 },
            Leap with { MoveStartTick = -1 },
            Leap with { MoveStartTick = 40 },                       // not before the settle tick
            Leap with { SettleTick = 48 },                          // less than 3 ticks before the end
            Leap with { HoldUntilTick = 49 },                       // the way outlasts the hold
            Leap with { Distance = 0f },
            Leap with { Distance = -1f },
            Dash with { Distance = 8f },                            // 0.5 m a tick
            Dash with { Distance = 7.3f },
            Leap with { MoveEndTick = int.MinValue },               // MoveEndTick - 3 must not wrap
            Leap with { MoveStartTick = int.MinValue },
            Leap with { SettleTick = int.MaxValue },
        ];

        Assert.All(broken, spec => Assert.False(spec.IsValid, spec.ToString()));

        foreach (SkillMotionSpec spec in new[] { Free, Stand, Leap, Dash })
        {
            Assert.False((spec with { Distance = float.NaN }).IsValid);
            Assert.False((spec with { Distance = float.PositiveInfinity }).IsValid);
            Assert.False((spec with { Distance = float.NegativeInfinity }).IsValid);
        }

        // The bounds themselves hold.
        Assert.True((Leap with { SettleTick = 47 }).IsValid);
        Assert.True((Leap with { MoveStartTick = 0 }).IsValid);
        Assert.True((Leap with { HoldUntilTick = 90 }).IsValid);
        Assert.True((Dash with { Distance = 7.2f }).IsValid);       // 0.45 m a tick
        Assert.True((Stand with { HoldUntilTick = 0 }).IsValid);
    }

    [Fact]
    public void Figures_Keep_Their_Order_And_Ignore_Nonsense()
    {
        SkillFigureSet figures = new();
        Assert.Equal(0, figures.Count);
        Assert.True(figures.Items.IsEmpty);

        for (int i = 0; i < 100; i++)
        {
            figures.Add(new SkillFigure(i, new Vector3(i, 1f, -i), i % 2 == 0));
        }

        figures.Add(new SkillFigure(200, new Vector3(float.NaN, 1f, 0f), false));
        figures.Add(new SkillFigure(201, new Vector3(0f, float.PositiveInfinity, 0f), false));
        figures.Add(new SkillFigure(202, new Vector3(0f, 1f, float.NegativeInfinity), true));

        Assert.Equal(100, figures.Count);
        Assert.Equal(100, figures.Items.Length);
        for (int i = 0; i < 100; i++)
        {
            Assert.Equal(new SkillFigure(i, new Vector3(i, 1f, -i), i % 2 == 0), figures.Items[i]);
        }

        figures.Clear();
        Assert.Equal(0, figures.Count);
        Assert.True(figures.Items.IsEmpty);

        figures.Add(new SkillFigure(7, new Vector3(1f, 2f, 3f), true));
        Assert.Equal(1, figures.Count);
        Assert.Equal(7, figures.Items[0].ActorId);
    }

    [Fact]
    public void Extreme_Numbers_Never_Throw()
    {
        int[] ticks = [int.MinValue, -1, 0, 1, int.MaxValue];
        float[] distances = [float.NaN, float.NegativeInfinity, float.PositiveInfinity, -1e30f, 0f, 1e30f, float.MaxValue];
        foreach (SkillMotionKind kind in new[] { SkillMotionKind.Free, SkillMotionKind.Leap, (SkillMotionKind)int.MaxValue })
        foreach (int hold in ticks)
        foreach (int start in ticks)
        foreach (int settle in ticks)
        foreach (int end in ticks)
        foreach (float distance in distances)
        {
            _ = new SkillMotionSpec(kind, hold, start, settle, end, distance).IsValid;
        }

        Assert.False(new SkillMotionSpec(SkillMotionKind.Dash, int.MaxValue, 0, 1, int.MaxValue, float.MaxValue).IsValid);

        SkillFigureSet figures = new();
        figures.Add(new SkillFigure(int.MinValue, new Vector3(1e30f, -1e30f, float.MaxValue), false));
        Assert.Equal(1, figures.Count);
    }

    [Fact]
    public void Members_Allocate_Nothing()
    {
        SkillFigureSet figures = new();
        SkillMotionSpec leap = Leap;
        SkillMotionSpec stand = Stand;
        int seen = 0;

        AllocationAssert.AtMost(0, () =>
        {
            figures.Clear();
            for (int i = 0; i < 20; i++)
            {
                figures.Add(new SkillFigure(i, new Vector3(i, 1f, 0f), false));
            }

            seen += figures.Count + figures.Items.Length + (leap.IsValid ? 1 : 0) + (stand.IsValid ? 1 : 0);
        });

        Assert.True(seen > 0);
    }
}
