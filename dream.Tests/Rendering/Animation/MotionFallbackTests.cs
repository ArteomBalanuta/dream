using Dream.Rendering.Animation;
using Dream.Rendering.Contracts;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.ActorAnimation;

// What plays when a clip is not there.
public sealed class MotionFallbackTests
{
    private static string Shows(MadeUpMoves clips, float speed, float degrees)
    {
        MotionCourse course = new(clips);
        course.Go(speed, degrees);
        course.Run(1f);
        return course.Pose.Report.Clip;
    }

    [Theory]
    [InlineData(new[] { "left-sprint" }, 4f, 90f, "left-run")]
    [InlineData(new[] { "left-sprint", "left-run" }, 4f, 90f, "left-walk")]
    [InlineData(new[] { "back-walk" }, .64f, 180f, "forward-walk")]
    [InlineData(new[] { "back-walk", "back-run", "back-sprint" }, 1.72f, 180f, "forward-walk")]
    [InlineData(new[] { "forward-run" }, 1.72f, 0f, "forward-walk")]
    public void AMissingGaitIsTheNextSlowerOfItsSectorThenTheWalk(string[] missing, float speed, float degrees, string clip)
    {
        MadeUpMoves clips = new();
        clips.Missing.UnionWith(missing);

        Assert.Equal(clip, Shows(clips, speed, degrees));
    }

    [Fact]
    public void WithoutAnyGaitTheFigureIdles()
    {
        MadeUpMoves clips = new();
        clips.Missing.UnionWith(["forward-walk", "forward-run", "forward-sprint"]);

        Assert.Equal("idle", Shows(clips, 1.72f, 0f));
    }

    [Fact]
    public void WithoutAirAndDeathClipsTheGaitGoesOnAndTheDeadStand()
    {
        MadeUpMoves clips = new();
        clips.Missing.UnionWith(["jump-takeoff", "jump-rise", "jump-fall", "jump-land", "die-back", "die-front"]);
        MotionCourse course = new(clips);
        course.Go(1.72f);
        course.Run(1f);
        course.Jump();
        course.Run(.3f);
        Assert.Equal("forward-run", course.Pose.Report.Clip);

        course.Run(1f);
        course.Go(0f);
        course.Facts = course.Facts with { IsAlive = false };
        course.Run(1f);
        Assert.True(course.Pose.IsDead);
        Assert.Equal("idle", course.Pose.Report.Clip);
    }

    // A refused file may lead to its fallback, in the end to idle: a whole idle is never added to the pose.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AMissingAdditiveClipAddsNothing(bool fallsBackToIdle)
    {
        MadeUpMoves clips = new();
        if (fallsBackToIdle)
        {
            clips.Instead["hit-front"] = "idle";
        }
        else
        {
            clips.Missing.Add("hit-front");
        }

        MotionCourse struck = new(clips), calm = new(clips);
        struck.Run(1f);
        calm.Run(1f);
        struck.Facts = struck.Facts with { HitSerial = 1 };
        // The flash of a hit lasts .32 s.
        for (int frame = 0; frame < 21; frame++)
        {
            Quaternion[] hit = MotionRig.Turns(struck.Step()), twin = MotionRig.Turns(calm.Step());
            for (int joint = 0; joint < hit.Length; joint++)
            {
                Assert.InRange(MotionRig.Degrees(twin[joint], hit[joint]), 0f, .1f);
            }
        }

        Assert.True(struck.Pose.HitFlash == 0f);
    }

    [Fact]
    public void ClipsThatLoadAfterTheFirstFramesAreAllFound()
    {
        MadeUpMoves clips = new() { Pending = 1 };
        MotionCourse course = new(clips);
        course.Go(1.72f, 90f);
        course.Run(.2f);
        Assert.Equal(string.Empty, course.Pose.Report.Clip);

        clips.Pending = 0;
        course.Run(1f);
        Assert.Equal("left-run", course.Pose.Report.Clip);
    }
}
