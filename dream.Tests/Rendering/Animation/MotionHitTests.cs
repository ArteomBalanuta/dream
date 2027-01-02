using Dream.Rendering.Animation;
using Dream.Rendering.Contracts;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.ActorAnimation;

// The reaction to a hit, by the side it came from.
public sealed class MotionHitTests
{
    private static Vector3 Head(ActorPose pose) => (pose.Joints[HumanJoints.IndexOf(HumanJoints.Head)] * pose.ModelMatrix).Row3.Xyz;

    // The furthest the head of a struck actor goes from that of one left alone.
    private static Vector3 Reaction(MotionCourse struck, MotionCourse calm, int frames = 20)
    {
        Vector3 most = Vector3.Zero;
        for (int i = 0; i < frames; i++)
        {
            Vector3 away = Head(struck.Step()) - Head(calm.Step());
            most = away.LengthSquared > most.LengthSquared ? away : most;
        }

        return most;
    }

    [Theory]
    [InlineData(0f, 1f)]
    [InlineData(0f, -1f)]
    [InlineData(1f, 0f)]
    [InlineData(-1f, 0f)]
    public void TheHeadGoesAwayFromTheBlowAndComesBack(float x, float z)
    {
        MotionCourse struck = new(), calm = new();
        struck.Run(1f);
        calm.Run(1f);
        struck.Facts = struck.Facts with { HitSerial = 1, HitFrom = new Vector3(x, 0f, z) };

        Vector3 most = Reaction(struck, calm);
        Assert.True(Vector3.Dot(most, new Vector3(x, 0f, z)) < -.02f, $"the head goes {most}");
        struck.Run(.5f);
        calm.Run(.5f);
        Assert.InRange((Head(struck.Pose) - Head(calm.Pose)).Length, 0f, .005f);
    }

    [Fact]
    public void WithoutADirectionTheBlowIsFromAhead()
    {
        MotionCourse struck = new(), calm = new();
        struck.Run(1f);
        calm.Run(1f);
        struck.Facts = struck.Facts with { HitSerial = 1 };

        Assert.True(Reaction(struck, calm).Z < -.02f);
    }

    [Fact]
    public void ASecondHitWithinFifteenHundredthsIsOneReaction()
    {
        MotionCourse twice = new(), once = new();
        twice.Run(1f);
        once.Run(1f);
        twice.Facts = twice.Facts with { HitSerial = 1 };
        once.Facts = once.Facts with { HitSerial = 1 };
        twice.Run(.1f);
        once.Run(.1f);
        twice.Facts = twice.Facts with { HitSerial = 2 };

        for (int i = 0; i < 20; i++)
        {
            Assert.InRange((Head(twice.Step()) - Head(once.Step())).Length, 0f, 1e-4f);
        }
    }

    [Fact]
    public void ABlowThatKillsShowsTheDeathAlone()
    {
        MotionCourse struck = new(), unstruck = new();
        struck.Run(1f);
        unstruck.Run(1f);
        struck.Facts = struck.Facts with { IsAlive = false, HitSerial = 1, HitFrom = Vector3.UnitZ };
        unstruck.Facts = unstruck.Facts with { IsAlive = false, HitFrom = Vector3.UnitZ };

        for (int i = 0; i < 20; i++)
        {
            Assert.InRange((Head(struck.Step()) - Head(unstruck.Step())).Length, 0f, 1e-4f);
        }
    }

    [Fact]
    public void AHitGoesOnThroughALanding()
    {
        MotionCourse struck = new(), calm = new();
        foreach (MotionCourse course in (MotionCourse[])[struck, calm])
        {
            course.Go(1.72f);
            course.Run(1f);
            course.Jump();
            course.Run(.95f);
        }

        struck.Facts = struck.Facts with { HitSerial = 1 };

        Assert.True(Reaction(struck, calm, 18).Length > .02f);
    }
}
