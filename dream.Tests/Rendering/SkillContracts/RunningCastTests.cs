using Dream.Rendering.SkillContracts;
using Dream.Simulation.Content;
using Dream.Tests.Utilities;
using Xunit;
using Vector3 = OpenTK.Mathematics.Vector3;

namespace Dream.Tests.Rendering.SkillContracts;

public sealed class RunningCastTests
{
    // A cast seen in one frame, which went from the previous age to the age.
    private static RunningCast Frame(float previous, float age, float endedAt = float.PositiveInfinity) => new()
    {
        CasterActorId = 3,
        Serial = 1,
        SkillKey = "skill.leap-slam",
        Kind = SkillKind.LeapStrike,
        PreviousAgeSeconds = previous,
        AgeSeconds = age,
        EndedAtSeconds = endedAt,
        BodyStopsAtSeconds = endedAt
    };

    [Theory]
    [InlineData(0.48f, 0.49f, false)]     // not there yet
    [InlineData(0.49f, 0.5f, true)]       // reached
    [InlineData(0.49f, 0.51f, true)]      // gone past
    [InlineData(0.5f, 0.51f, false)]      // passed the frame before
    [InlineData(-1f, 0.49f, false)]       // new, before the mark
    [InlineData(-1f, 0.7f, true)]         // new, already past it: nothing at the beginning is lost
    [InlineData(0.7f, 0.7f, false)]       // learnt late: not played again
    [InlineData(0.5f, 0.5f, false)]       // learnt late, on the mark
    public void A_Mark_Passes_In_One_Frame(float previous, float age, bool passed)
    {
        Assert.Equal(passed, Frame(previous, age).Passed(0.5f));
        Assert.False(Frame(previous, age).Ended);
    }

    [Fact]
    public void Nothing_Passes_After_An_Early_End()
    {
        // Cut short before the mark: the mark never passes, also in the frame that reaches it.
        Assert.False(Frame(0.3f, 0.4f, endedAt: 0.45f).Ended);
        Assert.True(Frame(0.4f, 0.45f, endedAt: 0.45f).Ended);
        Assert.True(Frame(0.49f, 0.51f, endedAt: 0.45f).Ended);
        Assert.False(Frame(0.49f, 0.51f, endedAt: 0.45f).Passed(0.5f));
        Assert.False(Frame(-1f, 0.7f, endedAt: 0.45f).Passed(0.5f));

        // A mark up to the end still passes.
        Assert.True(Frame(0.49f, 0.51f, endedAt: 0.5f).Passed(0.5f));
        Assert.True(Frame(-1f, 0.7f, endedAt: 0.45f).Passed(0.25f));

        // Its last mark reached is not an end.
        Assert.False(Frame(0.9f, 1.4f).Ended);
    }

    [Fact]
    public void The_Limits_For_Readers()
    {
        Assert.Equal(0.5f, RunningCast.LingerSeconds);
        Assert.Equal(128, RunningCast.MaxCasts);
    }

    [Fact]
    public void Extreme_Numbers_Never_Throw()
    {
        float[] numbers = [float.NaN, float.NegativeInfinity, float.PositiveInfinity, -1e30f, 1e30f];
        foreach (float number in numbers)
        {
            RunningCast cast = Frame(number, number, number);
            _ = cast.Ended;
            foreach (float mark in numbers)
            {
                _ = cast.Passed(mark);
            }
        }

        Assert.False(Frame(-1f, 1f).Passed(float.NaN));
        Assert.False(Frame(float.NaN, 1f).Passed(0.5f));
        Assert.False(Frame(-1f, float.NaN).Passed(0.5f));
        Assert.False(Frame(-1f, float.NaN).Ended);
        Assert.False(default(RunningCast).Ended && default(RunningCast).Passed(0f));
    }

    [Fact]
    public void Members_Allocate_Nothing()
    {
        float[] marks = [0.25f, 0.5f];
        float seen = 0f;

        AllocationAssert.AtMost(0, () =>
        {
            var cast = new RunningCast
            {
                SkillKey = "skill.leap-slam",
                Marks = marks,
                Target = Vector3.UnitX,
                PreviousAgeSeconds = -1f,
                AgeSeconds = 0.6f,
                EndedAtSeconds = float.PositiveInfinity
            };
            var strengthening = new Strengthening { ActorId = 3, RemainingSeconds = 1f, TotalSeconds = 10f };
            foreach (float mark in cast.Marks.Span)
            {
                seen += cast.Passed(mark) ? 1f : 0f;
            }

            seen += cast.Ended ? 0f : 1f;
            seen += cast.Target!.Value.X + strengthening.RemainingSeconds;
        });

        Assert.True(seen > 0f);
    }
}
