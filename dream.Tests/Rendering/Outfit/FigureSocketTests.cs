using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Rendering.Core;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.Outfit;

public class FigureSocketTests
{
    private static readonly ActorKey Actor = FigureStage.Actor;
    private static readonly Matrix4 Model = Matrix4.CreateRotationY(.7f) * Matrix4.CreateTranslation(2f, 0f, 3f);

    [Theory]
    [InlineData(true, FigureStage.Sword, AsyncResourceState.Ready, false, "grip-r")]
    [InlineData(true, FigureStage.Sword, AsyncResourceState.Ready, true, "grip-l")]
    [InlineData(false, FigureStage.Sword, AsyncResourceState.Ready, false, "grip-l")]
    [InlineData(false, FigureStage.Torch, AsyncResourceState.Ready, true, "grip-l")]
    [InlineData(true, FigureStage.Bow, AsyncResourceState.Ready, true, "grip-l")]
    [InlineData(true, FigureStage.Lantern, AsyncResourceState.Ready, false, "grip-r")]
    [InlineData(true, FigureStage.Lantern, AsyncResourceState.Pending, false, "grip-r")]
    [InlineData(false, FigureStage.Kite, AsyncResourceState.Ready, false, "shield-l")]
    [InlineData(false, FigureStage.Kite, AsyncResourceState.Pending, false, "old-shield-l")]
    [InlineData(false, FigureStage.Kite, AsyncResourceState.Failed, false, "old-shield-l")]
    [InlineData(true, FigureStage.Kite, AsyncResourceState.Ready, false, "shield-r")]
    [InlineData(true, FigureStage.Kite, AsyncResourceState.Pending, false, "old-shield-r")]
    public void AHeldItem_HangsOnTheSocketOfItsHandGripAndForm(
        bool mainHand, string item, AsyncResourceState state, bool mainHandInLeft, string socket)
    {
        FigureStage stage = new();
        stage.Meshes.Set(FigureStage.PathOf(item), state);
        ActorPose pose = Solve(stage, mainHandInLeft);

        stage.Draw(FigureStage.Request(Actor, mainHand ? new(item) : new(OffHand: item)));

        Assert.Equal(2, stage.Meshes.Draws.Count);
        Assert.Equal(pose.Sockets[HumanJoints.SocketIndexOf(socket)] * Model, stage.Meshes.Draws[1].Model);
    }

    [Theory]
    [InlineData(true, FigureStage.Torch, AsyncResourceState.Ready, false, "grip-r")]
    [InlineData(true, FigureStage.Torch, AsyncResourceState.Ready, true, "grip-l")]
    [InlineData(false, FigureStage.Torch, AsyncResourceState.Pending, false, "grip-l")]
    [InlineData(true, FigureStage.Lantern, AsyncResourceState.Ready, false, "grip-r")]
    [InlineData(false, FigureStage.Lantern, AsyncResourceState.Failed, false, "grip-l")]
    public void TheFlame_IsThatOfTheDrawnFormOnItsSocket(
        bool mainHand, string id, AsyncResourceState state, bool mainHandInLeft, string socket)
    {
        FigureStage stage = new();
        stage.Meshes.Set(FigureStage.PathOf(id), state);
        ActorPose pose = Solve(stage, mainHandInLeft);
        Assert.True(stage.Catalog.TryGet(id, out EquipmentItem? item));
        EquipmentItem form = state == AsyncResourceState.Ready ? item : stage.Catalog.WithoutModel(item);
        PlayerEquipmentVisuals shown = mainHand ? new(id) : new(OffHand: id);

        Assert.True(stage.Renderer.TryGetFlamePoint(Actor, "session", in shown, out Vector3 point));

        Assert.Equal(Vector3.TransformPosition(form.FlamePoint!.Value, pose.Sockets[HumanJoints.SocketIndexOf(socket)]), point);
    }

    private static ActorPose Solve(FigureStage stage, bool mainHandInLeft)
    {
        stage.Poses.Advance(Actor);
        ActorPose pose = stage.Poses.Solved(Actor);
        FigureStage.Pose(pose, Vector3.Zero, Model, mainHandInLeft: mainHandInLeft);
        stage.Renderer.BeginFrame();
        return pose;
    }
}
