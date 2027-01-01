using Dream.Rendering.Animation;
using Dream.Rendering.Contracts;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.ActorAnimation;

// Stage 0: what starts a figure fresh (phase .67, no fade from before), and what is not used.
public sealed class MotionResetTests
{
    private static MotionRig Walking()
    {
        MotionRig rig = new();
        rig.Move(.64f);
        rig.Run(.6f);
        return rig;
    }

    // A fresh figure that walks shows the walk at .67, plus this frame's step, with no idle left in it.
    private static void AssertFresh(MotionRig rig)
    {
        Assert.InRange(rig.Pose.Report.Phase, .66f, .7f);
        Quaternion[] walk = new Quaternion[HumanJoints.Count];
        rig.Clips.Sample(FakeHumanClips.Walk, rig.Pose.Report.Phase * FakeHumanClips.WalkSeconds, walk, out _);
        int arm = HumanJoints.IndexOf(HumanJoints.UpperarmL);
        Assert.InRange(MotionRig.Degrees(walk[arm], MotionRig.Turn(rig.Pose, arm)), 0f, .1f);
    }

    private static float Unfresh(MotionRig rig) => rig.Pose.Report.Phase;

    [Fact]
    public void ANewIdentityUnderTheSameKeyStartsFresh()
    {
        MotionRig rig = Walking();
        rig.Facts = rig.Facts with { Identity = "another" };
        rig.Step();

        AssertFresh(rig);
    }

    [Fact]
    public void ADiscontinuityStartsFresh()
    {
        MotionRig rig = Walking();
        rig.Facts = rig.Facts with { Discontinuity = true };
        rig.Step();

        AssertFresh(rig);
    }

    [Fact]
    public void AFrameOfFourTenthsOfASecondStartsFresh()
    {
        MotionRig rig = Walking();
        rig.Step(.4f);

        Assert.InRange(rig.Pose.Report.Phase, .66f, 1f);
    }

    [Fact]
    public void ADrawnStepOverThreeUnitsStartsFresh()
    {
        MotionRig rig = Walking();
        rig.Facts = rig.Facts with { Position = rig.Facts.Position + new Vector3(4f, 0f, 0f) };
        rig.Step();

        Assert.InRange(rig.Pose.Report.Phase, .66f, .7f);
    }

    [Fact]
    public void RespawnSnapsToIdle()
    {
        MotionRig rig = Walking();
        rig.Move(0f);
        rig.Facts = rig.Facts with { IsAlive = false };
        rig.Step();
        rig.Facts = rig.Facts with { IsAlive = true };
        rig.Step();

        int arm = HumanJoints.IndexOf(HumanJoints.UpperarmL);
        Assert.Equal("idle", rig.Pose.Report.Clip);
        Assert.InRange(MotionRig.Degrees(Quaternion.FromAxisAngle(Vector3.UnitZ, .7f), MotionRig.Turn(rig.Pose, arm)), 0f, .1f);
    }

    [Theory]
    [InlineData(.2f, false)]
    [InlineData(.4f, true)]
    public void AnActorLeftOutForLongStartsFresh(float away, bool fresh)
    {
        MotionRig rig = Walking();
        float phase = Unfresh(rig);
        for (float time = 0f; time < away - .001f; time += .05f)
        {
            rig.System.Advance([], .05f);
        }

        Assert.False(rig.System.TryGet(rig.Facts.Actor, out _));
        rig.System.Advance([rig.Facts], MotionRig.Frame);

        Assert.Equal(fresh ? .67f : phase, rig.Pose.Report.Phase, 3);
    }

    [Fact]
    public void ARevisionNeverRepeatsForAnActorThatReturnsAfterLong()
    {
        MotionRig rig = new();
        ActorKey other = new(ActorKind.Villager, 9);
        ActorMotionInputs second = rig.Facts with { Actor = other };
        rig.System.Advance([second], MotionRig.Frame);
        for (int i = 0; i < 20; i++)
        {
            rig.System.Advance([rig.Facts, second], MotionRig.Frame);
        }

        uint before = rig.Pose.Revision;
        for (int i = 0; i < 30; i++)
        {
            rig.System.Advance([], MotionRig.Frame);
        }

        rig.System.Advance([rig.Facts], MotionRig.Frame);

        Assert.True(rig.Pose.Revision > before, $"{rig.Pose.Revision} after {before}");
    }

    [Fact]
    public void ASnapThatIsPartlyHeightStartsFresh()
    {
        MotionRig rig = Walking();
        rig.Facts = rig.Facts with { Position = rig.Facts.Position + new Vector3(2.5f, 2f, 0f) };
        rig.Step();

        Assert.InRange(rig.Pose.Report.Phase, .66f, .7f);
    }

    // No work grows with the frames gone by: the record's revision is set in one step, above every retired one.
    [Fact]
    public void ARecordTakenLateInASessionIsReadyAtOnce()
    {
        MotionRig rig = new();
        for (int i = 0; i < 1000; i++)
        {
            rig.System.Advance([rig.Facts], MotionRig.Frame);
        }

        uint before = rig.Pose.Revision;
        for (int i = 0; i < 20; i++)
        {
            rig.System.Advance([], MotionRig.Frame);
        }

        ActorMotionInputs late = rig.Facts with { Actor = new ActorKey(ActorKind.Villager, 9) };
        rig.System.Advance([rig.Facts, late], MotionRig.Frame);

        Assert.InRange(rig.System.HeldPoses, 0, 1);
        Assert.True(rig.Solved(late.Actor).Revision > before);
        Assert.True(rig.Pose.Revision > before);
    }

    // Everything an actor keeps between frames goes with a fresh start: it looks like one never seen before.
    [Theory]
    [InlineData("identity")]
    [InlineData("teleport")]
    [InlineData("respawn")]
    [InlineData("absence")]
    public void NothingOfBeforeIsLeftAfterAFreshStart(string how)
    {
        MadeUpMoves clips = new();
        MotionCourse course = new(clips);
        course.Go(4f, 30f);
        course.Run(1f);
        course.Facing = 120f;
        course.Facts = course.Facts with { HitSerial = 3, HitFrom = Vector3.UnitX };
        course.Go(1.72f, -90f);
        course.Run(.05f);
        course.Jump();
        course.Run(.2f);

        ActorMotionInputs facts = course.Facts with
        {
            Position = new Vector3(0f, .5f, 0f), Velocity = Vector3.Zero, Facing = Vector3.UnitZ, MoveIntent = false,
            Grounded = true,
        };
        switch (how)
        {
            case "identity":
                facts = facts with { Identity = "another" };
                break;
            case "teleport":
                facts = facts with { Discontinuity = true };
                break;
            case "respawn":
                course.System.Advance([course.Facts with { IsAlive = false }], MotionRig.Frame);
                break;
            default:
                for (int i = 0; i < 6; i++)
                {
                    course.System.Advance([], .05f);
                }

                break;
        }

        course.System.Advance([facts], MotionRig.Frame);
        ActorMotionSystem unseen = new(clips);
        unseen.Advance([facts], MotionRig.Frame);

        Assert.True(unseen.TryGet(facts.Actor, out ActorPose? fresh));
        Assert.Equal(fresh.Joints.ToArray(), course.Pose.Joints.ToArray());
        Assert.Equal(fresh.ModelMatrix, course.Pose.ModelMatrix);
        Assert.Equal(fresh.HitFlash, course.Pose.HitFlash);
    }

    [Fact]
    public void NonFiniteInputHoldsTheLastPose()
    {
        MotionRig rig = Walking();
        ActorPose pose = rig.Pose;
        Matrix4[] joints = pose.Joints.ToArray();
        Matrix4 model = pose.ModelMatrix;
        uint revision = pose.Revision;
        ActorMotionInputs good = rig.Facts;

        foreach (ActorMotionInputs bad in (ActorMotionInputs[])[
            good with { Position = new Vector3(float.NaN, 0f, 0f) },
            good with { Velocity = new Vector3(0f, float.PositiveInfinity, 0f) },
            good with { Facing = new Vector3(0f, 0f, float.NaN) },
            good with { SkillAgeSeconds = float.NaN },
            good with { HitFrom = new Vector3(float.NaN) }])
        {
            rig.System.Advance([bad], MotionRig.Frame);

            Assert.Equal(joints, rig.Pose.Joints.ToArray());
            Assert.Equal(model, rig.Pose.ModelMatrix);
            Assert.NotEqual(revision, rig.Pose.Revision);
            revision = rig.Pose.Revision;
        }

        rig.System.Advance([good], float.NaN);
        Assert.Equal(model, rig.Pose.ModelMatrix);
    }

    [Fact]
    public void AnActorNeverSeenWithUsableFactsHasNoPose()
    {
        MotionRig rig = new();
        rig.System.Advance([rig.Facts with { Position = new Vector3(float.NaN) }], MotionRig.Frame);

        Assert.False(rig.System.TryGet(rig.Facts.Actor, out _));
    }

    [Fact]
    public void AnActorListedTwiceIsSolvedOnceFromItsFirstFacts()
    {
        MotionRig rig = Walking();
        uint before = rig.Pose.Revision;
        float phase = rig.Pose.Report.Phase;
        ActorMotionInputs still = rig.Facts;

        rig.System.Advance([still, still with { Position = still.Position + Vector3.UnitZ }], MotionRig.Frame);

        Assert.Equal(before + 1, rig.Pose.Revision);
        Assert.Equal(phase, rig.Pose.Report.Phase, 4);
    }
}
