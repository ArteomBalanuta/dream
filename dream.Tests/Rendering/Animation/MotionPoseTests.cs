using Dream.Rendering.Contracts;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.ActorAnimation;

public sealed class MotionPoseTests
{
    [Theory]
    [InlineData(.64f)]
    [InlineData(0f)]
    public void TheMatricesCarryTheClipsTurns(float speed)
    {
        MotionRig rig = new();
        rig.Move(speed);
        rig.Run(.7f);
        ActorAnimationReport report = rig.Pose.Report;
        int clip = speed > 0f ? FakeHumanClips.Walk : FakeHumanClips.Idle;
        Quaternion[] expected = new Quaternion[HumanJoints.Count];
        rig.Clips.Sample(clip, report.Phase * rig.Clips.Length(clip), expected, out _);

        foreach (string name in (string[])[HumanJoints.Spine1, HumanJoints.UpperarmL, HumanJoints.ForearmL, HumanJoints.ThighR, HumanJoints.ShinR, HumanJoints.FootR])
        {
            int joint = HumanJoints.IndexOf(name);
            float off = MotionRig.Degrees(expected[joint], MotionRig.Turn(rig.Pose, joint));
            Assert.True(off < .1f, $"{name} is {off} degrees off");
        }

        // A turned parent carries its child: the hand sits where the arm's turns put it.
        int upper = HumanJoints.IndexOf(HumanJoints.UpperarmL), fore = HumanJoints.IndexOf(HumanJoints.ForearmL);
        Vector3 offset = HumanJoints.RestPositions[fore] - HumanJoints.RestPositions[upper];
        Vector3 carried = rig.Pose.Joints[upper].Row3.Xyz + Vector3.Transform(offset, rig.Pose.Joints[upper].ExtractRotation());
        Assert.True((carried - rig.Pose.Joints[fore].Row3.Xyz).Length < 1e-4f);
    }

    [Fact]
    public void HalfJointsTakeHalfTheTurn_WalkingAndInAFade()
    {
        MotionRig rig = new();
        rig.Move(.64f);
        for (int i = 0; i < 90; i++)
        {
            if (i == 60)
            {
                rig.Move(0f);
            }

            ActorPose pose = rig.Step();
            foreach (HumanHalfJoint half in HumanJoints.Halves)
            {
                Quaternion whole = MotionRig.Turn(pose, half.Follows);
                Quaternion expected = Quaternion.Slerp(Quaternion.Identity, whole.W < 0f ? new Quaternion(-whole.Xyz, -whole.W) : whole, .5f);
                Assert.InRange(MotionRig.Degrees(expected, MotionRig.Turn(pose, half.Joint)), 0f, .1f);
            }
        }
    }

    [Fact]
    public void SocketsFollowTheirJoints()
    {
        MotionRig rig = new();
        rig.Move(.64f);
        rig.Run(.3f);
        ActorPose pose = rig.Pose;

        for (int i = 0; i < HumanJoints.Sockets.Length; i++)
        {
            HumanSocket socket = HumanJoints.Sockets[i];
            Assert.Equal(socket.Local * pose.Joints[socket.Joint], pose.Sockets[i]);
        }

        Assert.False(pose.MainHandInLeft);
    }

    [Fact]
    public void AnActorWithoutAFacingKeepsTheLastOne()
    {
        MotionRig rig = new();
        rig.Facts = rig.Facts with { Facing = Vector3.UnitX * 3f };
        rig.Step();
        Matrix4 turned = rig.Pose.ModelMatrix;

        rig.Facts = rig.Facts with { Facing = Vector3.Zero };

        Assert.Equal(turned, rig.Step().ModelMatrix);
    }
}
