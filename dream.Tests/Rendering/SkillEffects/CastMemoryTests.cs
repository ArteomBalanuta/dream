using Dream.Rendering.SkillEffects;
using Dream.Tests.Rendering.SkillEffects.Support;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.SkillEffects;

public class CastMemoryTests
{
    [Fact]
    public void Heights_Are_Probed_Once_And_In_Turn()
    {
        FakeWorld world = new() { Ground = at => at.X >= 100f ? null : at.X };
        ProbeBudget budget = new();
        CastMemory first = new(world, budget), second = new(world, budget);

        for (int place = 0; place < CastMemory.Heights; place++)
        {
            Assert.True(first.TryHeight(place, new Vector3(place, 0f, 0f), out float y));
            Assert.Equal(place, y);
        }

        // The 25th probe of the frame waits; what is known is still told, wherever it is asked from.
        Assert.False(second.TryHeight(0, new Vector3(7f, 0f, 0f), out _));
        Assert.True(first.TryHeight(3, new Vector3(50f, 0f, 0f), out float kept));
        Assert.Equal((3f, 24, 0), (kept, world.GroundProbes, budget.Left));

        budget.Left = ProbeBudget.PerFrame;
        Assert.True(second.TryHeight(0, new Vector3(7f, 0f, 0f), out float later));
        Assert.Equal(7f, later);

        // A place without ground is asked once.
        Assert.False(second.TryHeight(1, new Vector3(100f, 0f, 0f), out _));
        Assert.False(second.TryHeight(1, new Vector3(100f, 0f, 0f), out _));
        Assert.Equal(26, world.GroundProbes);

        // No place beyond the arrays, and nothing for a place that is not finite.
        Assert.False(second.TryHeight(CastMemory.Heights, Vector3.Zero, out _));
        Assert.False(second.TryHeight(-1, Vector3.Zero, out _));
        Assert.False(second.TryHeight(2, new Vector3(float.NaN, 0f, 0f), out _));
        Assert.Equal(26, world.GroundProbes);

        first.Reset();
        Assert.True(first.TryHeight(3, new Vector3(50f, 0f, 0f), out float again));
        Assert.Equal(50f, again);
    }

    [Fact]
    public void A_Ring_Lies_On_The_Highest_Ground_Near_Its_Middle()
    {
        // 0 in the middle, a step of 0.3 ahead, a wall of 1 m behind, a hole to the right.
        FakeWorld world = new() { Ground = at => at.X > 2f ? 0.3f : at.X < -2f ? 1f : at.Z > 2f ? null : 0f };
        ProbeBudget budget = new() { Left = 5 };
        CastMemory memory = new(world, budget);

        Assert.False(memory.TryRingHeight(new Vector3(0f, 0.5f, 0f), 3f, out _));   // 5 of 9
        budget.Left = ProbeBudget.PerFrame;
        Assert.True(memory.TryRingHeight(new Vector3(0f, 0.5f, 0f), 3f, out float y));
        Assert.Equal(0.3f, y);
        Assert.Equal(9, world.GroundProbes);

        Assert.True(memory.TryHeight(0, Vector3.Zero, out float middle));
        Assert.Equal(0f, middle);

        CastMemory hole = new(new FakeWorld { Ground = _ => null }, new ProbeBudget());
        Assert.False(hole.TryRingHeight(Vector3.Zero, 3f, out _));
    }

    [Fact]
    public void The_Body_Is_Kept_Every_Two_Ticks_Newest_First()
    {
        CastMemory memory = new(new FakeWorld(), new ProbeBudget());
        Assert.Equal(0, memory.PlaceCount);

        for (int tick = 0; tick < 21; tick++)
        {
            memory.Record(new Vector3(tick, 0f, 0f), tick / 64f);
        }

        Assert.Equal(CastMemory.Places, memory.PlaceCount);
        for (int i = 0; i < CastMemory.Places; i++)
        {
            Assert.Equal(20 - (2 * i), memory.PlaceBefore(i).X);
        }

        Assert.Equal(memory.PlaceBefore(CastMemory.Places - 1), memory.PlaceBefore(99));
        memory.Reset();
        Assert.Equal((0, Vector3.Zero), (memory.PlaceCount, memory.PlaceBefore(0)));
    }

    [Fact]
    public void A_Line_Is_Measured_Once()
    {
        FakeWorld world = new() { Free = 5f };
        CastMemory memory = new(world, new ProbeBudget());

        Assert.Equal(5f, memory.FreeLength(0, Vector3.Zero, Vector3.UnitX, 9f));
        world.Free = 2f;
        Assert.Equal(5f, memory.FreeLength(0, Vector3.Zero, Vector3.UnitX, 9f));
        Assert.Equal(2f, memory.FreeLength(7, Vector3.Zero, Vector3.UnitZ, 9f));
        Assert.Equal(0f, memory.FreeLength(8, Vector3.Zero, Vector3.UnitZ, 9f));
        Assert.Equal(0f, memory.FreeLength(1, Vector3.Zero, Vector3.UnitZ, float.NaN));
        Assert.Equal(2, world.LineProbes);
    }
}
