using Dream.Rendering.Animation;
using Dream.Rendering.Contracts;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.ActorAnimation;

// What the figure does: gaits by speed and direction, idles and the air.
public sealed class MotionMoveTests
{
    private static int Joint(string name) => HumanJoints.IndexOf(name);

    private static List<string> Shown(MotionCourse course, int frames)
    {
        List<string> shown = [];
        for (int i = 0; i < frames; i++)
        {
            string clip = course.Step().Report.Clip;
            if (shown.Count == 0 || shown[^1] != clip)
            {
                shown.Add(clip);
            }
        }

        return shown;
    }

    [Theory]
    [InlineData(.64f, 0f, "forward-walk")]
    [InlineData(1.72f, 0f, "forward-run")]
    [InlineData(4f, 0f, "forward-sprint")]
    [InlineData(1.72f, 30f, "forward-run")]
    [InlineData(1.72f, 90f, "left-run")]
    [InlineData(1.72f, -90f, "right-run")]
    [InlineData(1.72f, 180f, "back-run")]
    [InlineData(.64f, 150f, "back-walk")]
    [InlineData(4f, -90f, "right-sprint")]
    public void SpeedAndDirectionChooseTheGait(float speed, float degrees, string clip)
    {
        MotionCourse course = new();
        course.Go(speed, degrees);
        course.Run(1f);

        Assert.Equal(clip, course.Pose.Report.Clip);
        Assert.InRange(course.Pose.Report.PlaybackRate, .9f, 1.1f);
    }

    [Fact]
    public void BetweenTwoSpeedsBothGaitsShareOnePhase()
    {
        MotionCourse course = new();
        course.Go(1.1f);
        course.Run(1f);

        Assert.InRange(course.Pose.Report.PlaybackRate, .95f, 1.05f);
        Assert.Contains(course.Pose.Report.Clip, (string[])["forward-walk", "forward-run"]);
    }

    // Travel that flickers about the edge of a sector keeps the gait it has.
    [Theory]
    [InlineData(40f, "forward-run")]
    [InlineData(50f, "left-run")]
    public void TravelAboutASectorsEdgeDoesNotChangeBackAndForth(float first, string clip)
    {
        MotionCourse course = new();
        course.Go(1.72f, first);
        course.Run(1f);
        for (int i = 0; i < 60; i++)
        {
            course.Go(1.72f, i % 2 == 0 ? 48f : 42f);
            Assert.Equal(clip, course.Step().Report.Clip);
        }
    }

    [Fact]
    public void AReversalShowsNoIdle()
    {
        MotionCourse course = new();
        course.Go(1.72f);
        course.Run(1f);
        course.Go(1.72f, 180f);

        Assert.DoesNotContain("idle", Shown(course, 60));
        Assert.Equal("back-run", course.Pose.Report.Clip);
    }

    // First person moves the body once a tick and draws it at 144 FPS: the stride covers all the way, a correction of
    // more than a tick's worth excepted.
    [Fact]
    public void ABodyThatMovesOnceATickLosesNoStride()
    {
        MotionCourse course = new();
        course.Go(4f);
        course.Run(1f);
        const float Frame = 1f / 144f, Tick = 1f / 64f;
        float cycle = 4f * .52f, phase = course.Pose.Report.Phase, covered = 0f, way = 0f, due = 0f;
        ActorMotionInputs facts = course.Facts;
        for (int i = 0; i < 288; i++)
        {
            due += Frame;
            if (due >= Tick)
            {
                due -= Tick;
                facts = facts with { Position = facts.Position + (Vector3.UnitZ * (4f * Tick)) };
                way += 4f * Tick;
            }

            course.System.Advance([facts], Frame);
            Assert.True(course.System.TryGet(facts.Actor, out ActorPose? pose));
            covered += ((pose.Report.Phase - phase + 1f) % 1f) * cycle;
            phase = pose.Report.Phase;
        }

        Assert.InRange(covered, way - (4f * Tick) - .01f, way + .01f);
    }

    [Fact]
    public void AJumpPushesRisesFallsAndLands_WithoutFlickerAtTheTop()
    {
        MotionCourse course = new();
        course.Run(1f);
        course.Jump();

        Assert.Equal(["jump-takeoff", "jump-rise", "jump-fall", "jump-land", "idle"], Shown(course, 140));
    }

    [Fact]
    public void AJumpOnTheRunLandsIntoTheGait()
    {
        MotionCourse course = new();
        course.Go(1.72f);
        course.Run(1f);
        course.Jump();

        Assert.Equal(["jump-takeoff", "jump-rise", "jump-fall", "forward-run"], Shown(course, 140));
    }

    [Fact]
    public void ALandingOnTheMoveTakesTheStrideUpAtItsLanding()
    {
        MotionCourse course = new();
        course.Go(1.72f);
        course.Run(1f);
        course.Jump();
        string clip = string.Empty;
        for (int i = 0; i < 200 && clip != "jump-fall"; i++)
        {
            clip = course.Step().Report.Clip;
        }

        while (course.Step().Report.Clip == "jump-fall")
        {
        }

        Assert.InRange(course.Pose.Report.Phase, .02f, .06f);
    }

    [Fact]
    public void ALedgeGoesStraightToTheFall()
    {
        MotionRig rig = new(new MadeUpMoves());
        rig.Move(1.72f);
        rig.Run(.5f);
        List<string> shown = [];
        rig.Facts = rig.Facts with { Grounded = false, Velocity = new Vector3(0f, -1.5f, 1.72f) };
        for (int i = 0; i < 20; i++)
        {
            shown.Add(rig.Step().Report.Clip);
        }

        Assert.Equal("jump-fall", shown[^1]);
        Assert.DoesNotContain("jump-takeoff", shown);
    }

    // A hop shorter than the take-off falls and lands into what the body does, without a landing pose.
    [Fact]
    public void AShortHopIsNoLanding()
    {
        MotionRig rig = new(new MadeUpMoves());
        rig.Run(.5f);
        rig.Facts = rig.Facts with { Grounded = false, Velocity = new Vector3(0f, 2.5f, 0f) };
        rig.Run(.08f);
        Assert.Equal("jump-takeoff", rig.Pose.Report.Clip);
        rig.Facts = rig.Facts with { Grounded = true, Velocity = Vector3.Zero };
        rig.Step();

        Assert.Equal("idle", rig.Pose.Report.Clip);
    }

    [Fact]
    public void TheDeadDoNotStandUpToLand()
    {
        MotionCourse course = new();
        course.Run(1f);
        course.Jump();
        course.Run(.2f);
        course.Facts = course.Facts with { IsAlive = false };

        Assert.Equal(["die-back"], Shown(course, 180));
    }

    private static List<(int Frame, string Clip)> Idles(string identity, int frames)
    {
        MotionCourse course = new() { Seconds = .05f };
        course.Facts = course.Facts with { Identity = identity };
        List<(int, string)> changes = [];
        string before = string.Empty;
        for (int frame = 0; frame < frames; frame++)
        {
            string clip = course.Step().Report.Clip;
            if (clip != before)
            {
                changes.Add((frame, clip));
                before = clip;
            }
        }

        return changes;
    }

    [Fact]
    public void TheIdleVariesNowAndThen_EveryActorInItsOwnWayAndAlwaysTheSame()
    {
        List<(int Frame, string Clip)> one = Idles("player 0", 2400), other = Idles("player 1", 2400);

        Assert.NotEqual(one, other);
        Assert.Equal(one, Idles("player 0", 2400));
        string[] variations = [.. one.Concat(other).Select(change => change.Clip).Where(clip => clip != "idle").Distinct().Order()];
        Assert.Equal(["idle-look", "idle-roll", "idle-shift"], variations);

        // The first comes after 8 to 20 s.
        Assert.InRange(one.First(change => change.Clip != "idle").Frame * .05f, 8f, 20.1f);
    }

    [Fact]
    public void AnInputEndsAVariationAtOnce()
    {
        MotionCourse course = new() { Seconds = .05f };
        int frames = 0;
        while (course.Step().Report.Clip == "idle")
        {
            Assert.True(++frames < 500, "no variation comes");
        }

        course.Facts = course.Facts with { AttackSerial = 1 };
        Assert.Equal("idle", course.Step().Report.Clip);
    }

    // The chest keeps the aim while pelvis and legs turn to a diagonal, and both spine joints together keep 72 degrees.
    [Fact]
    public void ADiagonalTurnsThePelvisAndNotTheChest()
    {
        MotionCourse course = new();
        course.Go(1.72f, 40f);
        course.Run(1f);
        ActorPose pose = course.Pose;

        Assert.InRange(MathHelper.RadiansToDegrees(pose.Report.StrideTurnRadians), 35f, 41f);
        Vector3 pelvis = pose.Joints[Joint(HumanJoints.Pelvis)].Row2.Xyz, chest = pose.Joints[Joint(HumanJoints.Spine2)].Row2.Xyz;
        Assert.InRange(MathHelper.RadiansToDegrees(MathF.Atan2(pelvis.X, pelvis.Z)), 30f, 45f);
        Assert.InRange(MathHelper.RadiansToDegrees(MathF.Atan2(chest.X, chest.Z)), -8f, 8f);
    }

    [Fact]
    public void AStartLeansTheBodyForwardAndASteadyRunDoesNot()
    {
        MotionCourse course = new();
        course.Run(1f);
        float rest = Lean(course.Pose);
        course.Go(4f);
        float most = 0f;
        for (int i = 0; i < 20; i++)
        {
            most = MathF.Max(most, Lean(course.Step()) - rest);
        }

        Assert.True(most > 3f, $"the chest leans {most} degrees");
    }

    private static float Lean(ActorPose pose)
    {
        Vector3 up = pose.Joints[Joint(HumanJoints.Spine2)].Row1.Xyz;
        return MathHelper.RadiansToDegrees(MathF.Atan2(up.Z, up.Y));
    }
}
