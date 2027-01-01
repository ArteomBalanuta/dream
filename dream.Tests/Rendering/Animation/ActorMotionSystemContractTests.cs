using Dream.Rendering.Animation;
using Dream.Rendering.Contracts;
using Dream.Tests.Rendering.Contracts;
using Dream.Tests.Utilities;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.ActorAnimation;

public sealed class ActorMotionSystemContractTests : ActorPoseSourceContractTests
{
    protected override IActorPoseSource Create() => new ActorMotionSystem(new FakeHumanClips());

    protected override void Advance(IActorPoseSource source, params ReadOnlySpan<ActorKey> actors)
    {
        ActorMotionInputs[] inputs = new ActorMotionInputs[actors.Length];
        for (int i = 0; i < actors.Length; i++)
        {
            inputs[i] = new(actors[i], "same", Vector3.Zero, Vector3.UnitZ, Vector3.Zero, false, true, true, false);
        }

        ((ActorMotionSystem)source).Advance(inputs, MotionRig.Frame);
    }

    [Fact]
    public void WithoutClips_TheFigureStandsAtRestWhereTheActorIs()
    {
        ActorMotionSystem system = new();
        ActorKey actor = new(ActorKind.LocalPlayer, 0);
        system.Advance([new(actor, null, new Vector3(2f, 1f, 3f), Vector3.UnitX, Vector3.Zero, false, true, true, false)], .016f);

        Assert.True(system.TryGet(actor, out ActorPose? pose));
        float scale = HumanFigure.TargetWorldHeight / HumanFigure.RestHeight;
        Vector3 crown = Vector3.TransformPosition(new Vector3(0f, HumanFigure.RestHeight, 0f), pose.ModelMatrix);
        Vector3 ahead = Vector3.TransformPosition(Vector3.UnitZ, pose.ModelMatrix);
        Assert.True((crown - new Vector3(2f, 1.7f, 3f)).Length < 1e-4f, $"crown at {crown}");
        Assert.True((ahead - new Vector3(2f + scale, .5f, 3f)).Length < 1e-4f, $"+Z at {ahead}");
        for (int i = 0; i < HumanJoints.Sockets.Length; i++)
        {
            HumanSocket socket = HumanJoints.Sockets[i];
            Assert.Equal(socket.Local * Matrix4.CreateTranslation(HumanJoints.RestPositions[socket.Joint]), pose.Sockets[i]);
        }

        Assert.Equal(string.Empty, pose.Report.Clip);
    }

    [Fact]
    public void EightWalkingPlayersAllocateNothingAfterWarmUp()
    {
        ActorMotionSystem system = new(new FakeHumanClips());
        ActorMotionInputs[] actors = new ActorMotionInputs[8];
        for (int i = 0; i < actors.Length; i++)
        {
            actors[i] = new(new ActorKey(ActorKind.RemotePlayer, i), "p", Vector3.Zero, Vector3.UnitZ, Vector3.UnitZ, true, true, true, false);
        }

        int frame = 0;
        long bytes = AllocationAssert.AtMost(0, () =>
        {
            // Walk for a while, stand for a while: fades and contacts happen too.
            bool moving = ++frame % 40 < 20;
            for (int i = 0; i < actors.Length; i++)
            {
                actors[i] = actors[i] with
                {
                    Velocity = moving ? Vector3.UnitZ : Vector3.Zero,
                    MoveIntent = moving,
                    Position = actors[i].Position + (moving ? Vector3.UnitZ * MotionRig.Frame : Vector3.Zero),
                };
            }

            system.Advance(actors, MotionRig.Frame);
        });

        Assert.Equal(0L, bytes);
        Assert.True(system.TryGet(actors[7].Actor, out _));
    }
}
