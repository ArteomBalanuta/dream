using Dream.Rendering.Contracts;
using Dream.Tests.Support.Figure;
using Dream.Tests.Utilities;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.Contracts;

// What every IActorPoseSource promises. A version joins by deriving and saying how a frame comes about.
public abstract class ActorPoseSourceContractTests
{
    private static readonly ActorKey Local = new(ActorKind.LocalPlayer, 0);
    private static readonly ActorKey Remote = new(ActorKind.RemotePlayer, 7);

    // Shares its id with the local player, so only the kind tells them apart.
    private static readonly ActorKey Villager = new(ActorKind.Villager, 0);

    protected abstract IActorPoseSource Create();

    // A new frame in which exactly these actors are solved.
    protected abstract void Advance(IActorPoseSource source, params ReadOnlySpan<ActorKey> actors);

    // A version that needs a GL context runs the body on one.
    protected virtual void Run(Action test) => test();

    [Fact]
    public virtual void BeforeTheFirstFrameNoActorHasAPose() => Run(() =>
    {
        IActorPoseSource source = Create();

        AssertNoPose(source, Local);
    });

    [Fact]
    public virtual void AnUnknownActorHasNoPose() => Run(() =>
    {
        IActorPoseSource source = Create();

        Advance(source, Local);

        AssertNoPose(source, Remote);
        AssertNoPose(source, Villager);
        AssertNoPose(source, new ActorKey((ActorKind)200, -1));
    });

    [Fact]
    public virtual void ASolvedActorHasAWholeFinitePose() => Run(() =>
    {
        IActorPoseSource source = Create();

        Advance(source, Local, Remote, Villager);

        foreach (ActorKey actor in (ActorKey[])[Local, Remote, Villager])
        {
            ActorPose pose = Solved(source, actor);
            Assert.Equal(actor, pose.Actor);
            Assert.Equal(HumanJoints.Count, pose.Joints.Length);
            Assert.Equal(HumanJoints.Sockets.Length, pose.Sockets.Length);
            foreach (Matrix4 joint in pose.Joints)
            {
                AssertFinite(joint);
            }

            foreach (Matrix4 socket in pose.Sockets)
            {
                AssertFinite(socket);
            }

            AssertFinite(pose.ModelMatrix);
            Assert.InRange(pose.HitFlash, 0f, 1f);
            Assert.NotNull(pose.Report.Clip);
        }
    });

    [Fact]
    public virtual void TwoActorsDoNotShareAPose() => Run(() =>
    {
        IActorPoseSource source = Create();

        Advance(source, Local, Villager);

        Assert.NotSame(Solved(source, Local), Solved(source, Villager));
    });

    [Fact]
    public virtual void EveryFrameGivesEveryActorANewRevision() => Run(() =>
    {
        IActorPoseSource source = Create();
        Advance(source, Local, Remote);
        uint local = Solved(source, Local).Revision;
        uint remote = Solved(source, Remote).Revision;

        for (int frame = 0; frame < 3; frame++)
        {
            Advance(source, Local, Remote);

            Assert.NotEqual(local, Solved(source, Local).Revision);
            Assert.NotEqual(remote, Solved(source, Remote).Revision);
            local = Solved(source, Local).Revision;
            remote = Solved(source, Remote).Revision;
        }
    });

    [Fact]
    public virtual void AnActorLeftOutOfTheNewestFrameHasNoPose() => Run(() =>
    {
        IActorPoseSource source = Create();
        Advance(source, Local, Remote);

        Advance(source, Local);

        AssertNoPose(source, Remote);
        Solved(source, Local);

        Advance(source);

        AssertNoPose(source, Local);
    });

    [Fact]
    public virtual void AnActorThatComesBackHasANewRevision() => Run(() =>
    {
        IActorPoseSource source = Create();
        Advance(source, Local, Remote);
        uint before = Solved(source, Remote).Revision;
        Advance(source, Local, Villager);

        Advance(source, Local, Remote);

        ActorPose back = Solved(source, Remote);
        Assert.Equal(Remote, back.Actor);
        Assert.NotEqual(before, back.Revision);
    });

    [Fact]
    public virtual void PendingClipsIsNeverNegative() => Run(() =>
    {
        IActorPoseSource source = Create();
        Assert.True(source.PendingClips >= 0);

        Advance(source, Local);

        Assert.True(source.PendingClips >= 0);
    });

    [Fact]
    public virtual void AskingAllocatesNothing() => Run(() =>
    {
        IActorPoseSource source = Create();
        Advance(source, Local, Remote);
        int found = 0;

        long bytes = AllocationAssert.AtMost(0, () =>
        {
            found += source.TryGet(Local, out _) ? 1 : 0;
            found += source.TryGet(Remote, out _) ? 1 : 0;
            found += source.TryGet(Villager, out _) ? 1 : 0;
            found += source.PendingClips;
        });

        Assert.Equal(0L, bytes);
        Assert.True(found > 0);
    });

    private static ActorPose Solved(IActorPoseSource source, ActorKey actor)
    {
        Assert.True(source.TryGet(actor, out ActorPose? pose), $"{actor} has no pose.");
        Assert.NotNull(pose);
        return pose;
    }

    private static void AssertNoPose(IActorPoseSource source, ActorKey actor)
    {
        Assert.False(source.TryGet(actor, out ActorPose? pose), $"{actor} has a pose.");
        Assert.Null(pose);
    }

    private static void AssertFinite(Matrix4 matrix)
    {
        foreach (Vector4 row in (Vector4[])[matrix.Row0, matrix.Row1, matrix.Row2, matrix.Row3])
        {
            Assert.True(
                float.IsFinite(row.X) && float.IsFinite(row.Y) && float.IsFinite(row.Z) && float.IsFinite(row.W),
                $"Not finite: {matrix}");
        }
    }
}

public sealed class StandInActorPosesTests : ActorPoseSourceContractTests
{
    private static readonly ActorKey Local = new(ActorKind.LocalPlayer, 0);
    private static readonly ActorKey Remote = new(ActorKind.RemotePlayer, 7);

    protected override IActorPoseSource Create() => new StandInActorPoses();

    protected override void Advance(IActorPoseSource source, params ReadOnlySpan<ActorKey> actors) =>
        ((StandInActorPoses)source).Advance(actors);

    [Fact]
    public void APoseIsAtRestUntilATestWritesIt()
    {
        StandInActorPoses poses = new();

        poses.Advance(Local);

        AssertAtRest(poses.Solved(Local));
    }

    [Fact]
    public void WhatATestWritesIsReadBackAndKeptWhileTheActorStays()
    {
        StandInActorPoses poses = new();
        poses.Advance(Local);
        Write(poses.Solved(Local));
        uint written = poses.Solved(Local).Revision;

        poses.Advance(Local, Remote);

        Assert.True(poses.TryGet(Local, out ActorPose? pose));
        Assert.NotEqual(written, pose.Revision);
        Assert.Equal(Matrix4.CreateRotationX(1f), pose.Joints[1]);
        Assert.Equal(Matrix4.CreateRotationY(1f), pose.Sockets[0]);
        Assert.Equal(Matrix4.CreateTranslation(1f, 2f, 3f), pose.ModelMatrix);
        Assert.Equal(.5f, pose.HitFlash);
        Assert.True(pose.IsDead);
        Assert.True(pose.MainHandInLeft);
        Assert.Equal("walk", pose.Report.Clip);
        AssertAtRest(poses.Solved(Remote));
    }

    [Fact]
    public void AnActorThatComesBackIsAtRestWithNothingOfAnotherActor()
    {
        StandInActorPoses poses = new();
        poses.Advance(Local);
        Write(poses.Solved(Local));
        uint before = poses.Solved(Local).Revision;
        poses.Advance(Remote);
        Write(poses.Solved(Remote));

        poses.Advance(Local, Remote);

        ActorPose back = poses.Solved(Local);
        Assert.NotEqual(before, back.Revision);
        AssertAtRest(back);
    }

    [Fact]
    public void AnActorListedTwiceIsSolvedOnce()
    {
        StandInActorPoses poses = new();
        poses.Advance(Local);
        uint before = poses.Solved(Local).Revision;

        poses.Advance(Local, Local);

        Assert.Equal(before + 1, poses.Solved(Local).Revision);
    }

    [Fact]
    public void SolvedRefusesAnActorThatIsNotInTheFrame()
    {
        StandInActorPoses poses = new();
        poses.Advance(Local);
        poses.Advance(Remote);

        Assert.Throws<InvalidOperationException>(() => poses.Solved(Local));
    }

    [Fact]
    public void ATestSetsThePendingClips()
    {
        StandInActorPoses poses = new() { PendingClips = 3 };

        Assert.Equal(3, poses.PendingClips);
    }

    private static void Write(ActorPose pose)
    {
        pose.WritableJoints[1] = Matrix4.CreateRotationX(1f);
        pose.WritableSockets[0] = Matrix4.CreateRotationY(1f);
        pose.Publish(Matrix4.CreateTranslation(1f, 2f, 3f), .5f, true, true, new("walk", .25f, 1f, null, 0f, 0f));
    }

    private static void AssertAtRest(ActorPose pose)
    {
        foreach (Matrix4 joint in pose.Joints)
        {
            Assert.Equal(Matrix4.Identity, joint);
        }

        foreach (Matrix4 socket in pose.Sockets)
        {
            Assert.Equal(Matrix4.Identity, socket);
        }

        Assert.Equal(Matrix4.Identity, pose.ModelMatrix);
        Assert.Equal(0f, pose.HitFlash);
        Assert.False(pose.IsDead);
        Assert.False(pose.MainHandInLeft);
    }
}
