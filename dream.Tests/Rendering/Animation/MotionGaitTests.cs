using Dream.Rendering.Contracts;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.ActorAnimation;

public sealed class MotionGaitTests
{
    [Theory]
    [InlineData(.1f, "idle", 1f)]
    [InlineData(.64f, "forward-walk", 1f)]
    [InlineData(1.72f, "forward-walk", 2.6875f)]
    public void TheSpeedChoosesTheClipAndItsRate(float speed, string clip, float rate)
    {
        MotionRig rig = new();
        rig.Move(speed);
        rig.Run(.5f);

        Assert.Equal(clip, rig.Pose.Report.Clip);
        Assert.Equal(rate, rig.Pose.Report.PlaybackRate, 2);
        Assert.Null(rig.Pose.Report.UpperClip);
        Assert.Equal(0f, rig.Pose.Report.StrideTurnRadians);
    }

    [Fact]
    public void WalkingStartsAboveAndEndsBelowItsOwnSpeed()
    {
        MotionRig rig = new();
        rig.Facts = rig.Facts with { Velocity = Vector3.UnitZ * .3f };
        rig.Run(.5f);
        Assert.Equal("idle", rig.Pose.Report.Clip);

        rig.Facts = rig.Facts with { Velocity = Vector3.UnitZ * .4f };
        rig.Run(.5f);
        Assert.Equal("forward-walk", rig.Pose.Report.Clip);

        rig.Facts = rig.Facts with { Velocity = Vector3.UnitZ * .25f };
        rig.Run(.5f);
        Assert.Equal("forward-walk", rig.Pose.Report.Clip);

        rig.Facts = rig.Facts with { Velocity = Vector3.UnitZ * .2f };
        rig.Run(.5f);
        Assert.Equal("idle", rig.Pose.Report.Clip);
    }

    [Theory]
    [InlineData(1f / 30f)]
    [InlineData(1f / 60f)]
    [InlineData(1f / 144f)]
    public void AHeldMovementKeepsTheGaitThroughAShortStandstillOnly(float frame)
    {
        MotionRig rig = new();
        rig.Move(1f);
        rig.Run(.5f, frame);

        rig.Facts = rig.Facts with { Velocity = Vector3.Zero, MoveIntent = true };
        rig.Run(.1f, frame);
        Assert.Equal("forward-walk", rig.Pose.Report.Clip);

        rig.Run(.4f, frame);
        Assert.Equal("idle", rig.Pose.Report.Clip);
    }

    [Fact]
    public void AfterAHeldStandstillTheFigureWalksAgain_AndEachStandstillIsCountedAnew()
    {
        MotionRig rig = new();
        rig.Move(1f);
        rig.Run(.5f);
        rig.Facts = rig.Facts with { Velocity = Vector3.Zero, MoveIntent = true };
        rig.Run(1f);
        Assert.Equal("idle", rig.Pose.Report.Clip);

        for (int i = 0; i < 4; i++)
        {
            rig.Move(1f);
            rig.Step();
            Assert.Equal("forward-walk", rig.Pose.Report.Clip);

            rig.Facts = rig.Facts with { Velocity = Vector3.Zero, MoveIntent = true };
            rig.Run(.1f);
            Assert.Equal("forward-walk", rig.Pose.Report.Clip);
        }
    }

    [Fact]
    public void WithoutAHeldMovementAStopIdlesAtOnce()
    {
        MotionRig rig = new();
        rig.Move(1f);
        rig.Run(.5f);

        rig.Move(0f);
        rig.Step();

        Assert.Equal("idle", rig.Pose.Report.Clip);
    }

    [Fact]
    public void ThePhaseFollowsTheDrawnDistanceUpToSixUnitsASecond()
    {
        MotionRig rig = new();
        rig.Move(1f);
        rig.Run(.5f);
        float stride = FakeHumanClips.WalkSpeed * FakeHumanClips.WalkSeconds;
        float before = rig.Pose.Report.Phase;

        rig.Facts = rig.Facts with { Position = rig.Facts.Position + (Vector3.UnitZ * .03f), Velocity = Vector3.UnitZ };
        rig.System.Advance([rig.Facts], MotionRig.Frame);
        Assert.Equal((before + (.03f / stride)) % 1f, rig.Pose.Report.Phase, 4);

        before = rig.Pose.Report.Phase;
        rig.Facts = rig.Facts with { Position = rig.Facts.Position + (Vector3.UnitZ * 1f) };
        rig.System.Advance([rig.Facts], MotionRig.Frame);
        Assert.Equal((before + (6f * MotionRig.Frame / stride)) % 1f, rig.Pose.Report.Phase, 4);
    }

    [Theory]
    [InlineData(.64f)]
    [InlineData(1f)]
    [InlineData(1.72f)]
    public void APlantedFootSlidesLessThanEightPercentOfTheGroundSpeed(float speed)
    {
        MotionRig rig = new();
        rig.Move(speed);
        rig.Run(1f);
        float slid = 0f, travelled = 0f;
        Vector3[] before = MotionRig.Sole(rig.Pose, left: true);
        for (int i = 0; i < 240; i++)
        {
            ActorPose pose = rig.Step(1f / 120f);
            Vector3[] now = MotionRig.Sole(pose, left: true);
            float phase = pose.Report.Phase;
            if (phase is > .05f and < .45f)
            {
                slid += (now[0] - before[0]).Xz.Length;
                travelled += speed / 120f;
                Assert.InRange(now[0].Y, -.005f, .005f);
            }

            before = now;
        }

        Assert.True(travelled > 0f);
        Assert.True(slid < .08f * travelled, $"slid {slid:0.###} of {travelled:0.###}");
    }

    [Fact]
    public void TheLowestSoleStandsOnTheGround_ThroughStartsStopsAndSteadyWalking()
    {
        MotionRig rig = new();
        for (int i = 0; i < 300; i++)
        {
            if (i % 75 == 0)
            {
                rig.Move(i % 150 == 0 ? .64f : 0f);
            }

            ActorPose pose = rig.Step();
            float lowest = MotionRig.Sole(pose, true).Concat(MotionRig.Sole(pose, false)).Min(p => p.Y);
            Assert.InRange(lowest, -1e-4f, 1e-4f);
        }
    }

    [Theory]
    [InlineData(90f)]
    [InlineData(180f)]
    public void OtherDirectionsUseTheForwardClip(float degrees)
    {
        MotionRig rig = new();
        rig.Move(1f, degrees);
        rig.Run(.5f);

        Assert.Equal("forward-walk", rig.Pose.Report.Clip);
    }

    [Fact]
    public void TheDeadStandStillAndSaySo_AndTheAirborneGoOnWalking()
    {
        MotionRig rig = new();
        rig.Move(1f);
        rig.Facts = rig.Facts with { Grounded = false };
        rig.Run(.5f);
        Assert.Equal("forward-walk", rig.Pose.Report.Clip);

        rig.Move(0f);
        rig.Facts = rig.Facts with { Grounded = true, IsAlive = false };
        rig.Run(.5f);
        Assert.True(rig.Pose.IsDead);
        Assert.Equal("idle", rig.Pose.Report.Clip);
    }

    [Fact]
    public void WithoutTheWalkClipAMovingActorIdles()
    {
        MotionRig rig = new(new FakeHumanClips { HasWalk = false });
        rig.Move(1f);
        rig.Run(.5f);

        Assert.Equal("idle", rig.Pose.Report.Clip);
    }

    [Fact]
    public void ClipsStillLoadingGiveTheRestPoseAndAreCounted_ThenTheyPlay()
    {
        FakeHumanClips clips = new() { Pending = 2, HasIdle = false, HasWalk = false };
        MotionRig rig = new(clips);
        rig.Step();
        Assert.Equal(2, rig.System.PendingClips);
        Assert.Equal(string.Empty, rig.Pose.Report.Clip);
        int arm = HumanJoints.IndexOf(HumanJoints.UpperarmL);
        Assert.InRange(MotionRig.Degrees(Quaternion.Identity, MotionRig.Turn(rig.Pose, arm)), 0f, .1f);

        clips.Pending = 0;
        clips.HasIdle = clips.HasWalk = true;
        rig.Run(.5f);

        Assert.Equal(0, rig.System.PendingClips);
        Assert.Equal("idle", rig.Pose.Report.Clip);
        Assert.InRange(MotionRig.Degrees(Quaternion.Identity, MotionRig.Turn(rig.Pose, arm)), 39f, 41f);
    }
}
