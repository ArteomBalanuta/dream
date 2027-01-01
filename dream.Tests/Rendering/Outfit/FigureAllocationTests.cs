using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Rendering.Core;
using Dream.Tests.Utilities;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.Outfit;

public class FigureAllocationTests
{
    [Fact]
    public void EightGearedFigures_AllocateNothingInAFrameAfterWarmUp()
    {
        FigureStage stage = new();
        stage.Meshes.Set(FigureStage.PathOf(FigureStage.Helm), AsyncResourceState.Pending);
        stage.Meshes.Set(FigureStage.PathOf(FigureStage.Gauntlets), AsyncResourceState.Failed);
        ActorKey[] actors = [.. Enumerable.Range(1, 8).Select(id => new ActorKey(ActorKind.RemotePlayer, id))];
        PlayerEquipmentVisuals shown = new(
            FigureStage.Torch, FigureStage.Kite, FigureStage.Helm, FigureStage.Cuirass, FigureStage.Gauntlets,
            FigureStage.Boots, "worn.legs.chain-chausses", "worn.back.travel-cloak", "worn.companion.ember-wisp");
        List<Vector3> corners = new(1024);
        stage.Meshes.Recording = false;
        Frame();
        Assert.True(stage.Renderer.TryAppendBounds(actors[0], [], out _));

        AllocationAssert.AtMost(0, Frame, iterations: 600);

        void Frame()
        {
            stage.Poses.Advance(actors);
            stage.Renderer.ClearCasters();
            stage.Renderer.BeginFrame();
            foreach (ActorKey actor in actors)
            {
                stage.Draw(FigureStage.Request(actor, shown, silhouette: actor.Id == 1));
                stage.Renderer.TryGetFlamePoint(actor, "session", in shown, out _);
                corners.Clear();
                stage.Renderer.TryAppendBounds(actor, corners, out _);
                stage.Renderer.TryGetAnimation(actor, out _);
            }
        }
    }
}
