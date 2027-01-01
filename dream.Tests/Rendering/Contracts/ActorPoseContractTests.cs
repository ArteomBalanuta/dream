using Dream.Rendering.Animation;
using Dream.Rendering.Contracts;
using Dream.Tests.Utilities;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.Contracts;

public sealed class ActorPoseContractTests
{
    private static readonly ActorKey Local = new(ActorKind.LocalPlayer, 0);
    private static readonly ActorKey Remote = new(ActorKind.RemotePlayer, 7);

    private static ActorAnimationReport Report() => new("walk", .25f, 1.5f, "swing", .1f, .3f);

    [Fact]
    public void Inputs_DefaultToNoCastInCombatAndEmptyHands()
    {
        ActorMotionInputs inputs = new(Local, null, default, default, default, false, true, true, false);

        Assert.Equal(float.PositiveInfinity, inputs.SkillAgeSeconds);
        Assert.True(inputs.InCombat);
        Assert.False(inputs.SkillNeedsCombat);
        Assert.Equal(0, inputs.AttackSerial);
        Assert.Equal(0, inputs.SkillSerial);
        Assert.Equal(0, inputs.HitSerial);
        Assert.Null(inputs.SkillKey);
        Assert.True(inputs.SkillMarks.IsEmpty);
        Assert.Null(inputs.MainHand);
        Assert.Null(inputs.OffHand);
        Assert.False(inputs.WearsCloth);
    }

    [Fact]
    public void ANewPose_HasTheGivenSizes_IdentityMatrices_AndRevisionZero()
    {
        ActorPose pose = new(Remote, 5, 3);

        Assert.Equal(Remote, pose.Actor);
        Assert.Equal(0u, pose.Revision);
        AssertRest(pose, 5, 3);
    }

    [Fact]
    public void Publish_ShowsWhatWasWritten_AndRaisesTheRevisionByOne()
    {
        ActorPose pose = new(Local, 2, 1);
        Matrix4 model = Matrix4.CreateTranslation(1f, 2f, 3f);
        Matrix4 joint = Matrix4.CreateRotationY(1f);
        Matrix4 socket = Matrix4.CreateTranslation(0f, 1f, 0f);
        pose.WritableJoints[1] = joint;
        pose.WritableSockets[0] = socket;

        pose.Publish(in model, .5f, true, true, Report());

        Assert.Equal(1u, pose.Revision);
        Assert.Equal(model, pose.ModelMatrix);
        Assert.Equal(joint, pose.Joints[1]);
        Assert.Equal(socket, pose.Sockets[0]);
        Assert.Equal(.5f, pose.HitFlash);
        Assert.True(pose.IsDead);
        Assert.True(pose.MainHandInLeft);
        Assert.Equal(Report(), pose.Report);
    }

    [Fact]
    public void Assign_ServesAnotherActorFromTheRestPose()
    {
        ActorPose pose = new(Local, 2, 1);
        pose.WritableJoints[0] = Matrix4.CreateRotationX(1f);
        pose.WritableSockets[0] = Matrix4.CreateRotationZ(1f);
        pose.Publish(Matrix4.CreateTranslation(1f, 0f, 0f), 1f, true, true, Report());

        pose.Assign(Remote);

        Assert.Equal(Remote, pose.Actor);
        Assert.Equal(2u, pose.Revision);
        AssertRest(pose, 2, 1);
    }

    [Fact]
    public void FillingAndReadingAPose_AllocatesNothing()
    {
        ActorPose pose = new(Local, 40, 8);
        ActorAnimationReport report = Report();
        float sum = 0f;

        long bytes = AllocationAssert.AtMost(0, () =>
        {
            pose.WritableJoints[39] = Matrix4.Identity;
            pose.WritableSockets[7] = Matrix4.Identity;
            pose.Publish(Matrix4.Identity, .1f, false, false, in report);
            sum += pose.Joints[39].M11 + pose.Sockets[7].M11 + pose.ModelMatrix.M11 + pose.Report.Phase;
            pose.Assign(Remote);
        });

        Assert.Equal(0L, bytes);
        Assert.True(sum > 0f);
    }

    [Fact]
    public void WithoutAnyClip_AnActorStandsInTheRestPose_WithNoEnemiesOrPendingClips_AndAllocatesNothing()
    {
        ActorMotionSystem system = new();
        ActorMotionInputs[] actors = [new(Local, "me", default, Vector3.UnitZ, default, false, true, true, false)];
        ActorPose? pose = null;
        int counted = 0;

        long bytes = AllocationAssert.AtMost(0, () =>
        {
            system.Advance(actors, 1f / 60f);
            IActorPoseSource poses = system;
            poses.TryGet(Local, out pose);
            counted += poses.PendingClips + ((IEnemyPoseSource)system).Enemies.Length;
        });

        Assert.Equal(0L, bytes);
        Assert.Equal(0, counted);
        Assert.NotNull(pose);
        for (int joint = 0; joint < HumanJoints.Count; joint++)
        {
            Assert.Equal(Matrix4.CreateTranslation(HumanJoints.RestPositions[joint]), pose.Joints[joint]);
        }
    }

    private static void AssertRest(ActorPose pose, int joints, int sockets)
    {
        Assert.Equal(joints, pose.Joints.Length);
        Assert.Equal(sockets, pose.Sockets.Length);
        foreach (Matrix4 matrix in pose.Joints)
        {
            Assert.Equal(Matrix4.Identity, matrix);
        }

        foreach (Matrix4 matrix in pose.Sockets)
        {
            Assert.Equal(Matrix4.Identity, matrix);
        }

        Assert.Equal(Matrix4.Identity, pose.ModelMatrix);
        Assert.Equal(0f, pose.HitFlash);
        Assert.False(pose.IsDead);
        Assert.False(pose.MainHandInLeft);
        Assert.Equal(new ActorAnimationReport(string.Empty, 0f, 0f, null, 0f, 0f), pose.Report);
    }
}
