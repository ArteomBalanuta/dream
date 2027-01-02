using Dream.Rendering.Animation;
using Dream.Rendering.Contracts;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.ActorAnimation;

// The fall of the dead, by the side of the blow.
public sealed class MotionDeathTests
{
    private static float Height(ActorPose pose, string joint) =>
        (pose.Joints[HumanJoints.IndexOf(joint)] * pose.ModelMatrix).Row3.Y;

    [Theory]
    [InlineData(1f, "die-back", 0f)]
    [InlineData(-1f, "die-front", 0f)]
    [InlineData(1f, "die-back", 2.5f)]
    [InlineData(-1f, "die-front", 2.5f)]
    public void TheDeadFallFasterAndFasterAndLieThere(float ahead, string clip, float speed)
    {
        MotionCourse course = new();
        course.Go(speed);
        course.Run(1f);
        course.Go(0f);
        course.Facts = course.Facts with { IsAlive = false, HitFrom = Vector3.UnitZ * ahead };
        List<float> heights = [];
        for (int frame = 0; frame < 150; frame++)
        {
            heights.Add(Height(course.Step(), HumanJoints.Pelvis));
        }

        ActorPose pose = course.Pose;
        Assert.Equal(clip, pose.Report.Clip);
        Assert.Equal(1f, pose.Report.Phase, 3);
        for (int frame = 1; frame < heights.Count; frame++)
        {
            Assert.True(heights[frame] <= heights[frame - 1] + .002f, $"the pelvis rises in frame {frame}");
        }

        // From the end of the fade into the fall to its last frame.
        int last = heights.FindIndex(height => height <= heights[^1] + .0005f);
        Assert.True(MotionMeasures.Gathers(heights[12..(last + 1)]), "the fall does not gather speed");
        Assert.InRange(Height(pose, HumanJoints.Head), 0f, .3f);
        Assert.InRange(Height(course.Step(), HumanJoints.Pelvis), heights[^1] - 1e-4f, heights[^1] + 1e-4f);

        course.Facts = course.Facts with { IsAlive = true };
        Assert.Equal("idle", course.Step().Report.Clip);
    }

    [Fact]
    public void TheMeasureRefusesAFallThatPauses()
    {
        float[] pauses = [.. Enumerable.Range(0, 20).Select(i => 1f - (i * .025f)), .. Enumerable.Repeat(.525f, 20), .4f, .2f, 0f];

        Assert.False(MotionMeasures.Gathers(pauses));
    }

    [Theory]
    [InlineData(0f, "die-back")]
    [InlineData(-1f, "die-front")]
    public void SeenDeadForTheFirstTimeItLiesThere(float ahead, string clip)
    {
        MotionCourse course = new();
        course.Facts = course.Facts with { IsAlive = false, HitFrom = Vector3.UnitZ * ahead };
        ActorPose pose = course.Step();

        Assert.Equal(clip, pose.Report.Clip);
        Assert.Equal(1f, pose.Report.Phase, 3);
        Assert.InRange(Height(pose, HumanJoints.Head), 0f, .3f);
    }

    [Fact]
    public void KilledInTheAirItFallsFromWhereItIs()
    {
        MotionCourse course = new();
        course.Run(1f);
        course.Jump();
        course.Run(.4f);
        float before = Height(course.Pose, HumanJoints.Pelvis);
        course.Facts = course.Facts with { IsAlive = false };

        Assert.InRange(Height(course.Step(), HumanJoints.Pelvis), before - .15f, before + .15f);
        Assert.Equal("die-back", course.Pose.Report.Clip);
    }

    [Fact]
    public void KilledWithoutADirectionItDoesNotFallByAnOlderHit()
    {
        MotionCourse course = new();
        course.Run(1f);
        course.Facts = course.Facts with { HitSerial = course.Facts.HitSerial + 1, HitFrom = -Vector3.UnitZ };
        course.Step();
        course.Facts = course.Facts with { HitFrom = Vector3.Zero };
        course.Run(2f);
        course.Facts = course.Facts with { IsAlive = false };

        Assert.Equal("die-back", course.Step().Report.Clip);
    }
}
