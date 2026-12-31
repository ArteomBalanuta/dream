using Dream.Rendering.Contracts;
using Dream.Rendering.Outfit;
using Dream.Tests.Support.Figure;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.Outfit;

public class FigureRendererTests
{
    private static readonly ActorKey Actor = FigureStage.Actor;

    [Fact]
    public void WithoutAPose_NothingIsDrawnAndEachKindOfActorIsLoggedOnce()
    {
        FigureStage stage = new();
        stage.Renderer.BeginFrame();

        Assert.False(stage.Draw(FigureStage.Request(Actor)));
        Assert.False(stage.Draw(FigureStage.Request(Actor)));
        Assert.False(stage.Draw(FigureStage.Request(new ActorKey(ActorKind.RemotePlayer, 8))));
        Assert.Single(stage.Log);
        Assert.False(stage.Draw(FigureStage.Request(new ActorKey(ActorKind.Villager, 1))));

        Assert.Equal(2, stage.Log.Count);
        Assert.NotEqual(stage.Log[0], stage.Log[1]);
        Assert.Empty(stage.Meshes.Requests);
        Assert.Empty(stage.Meshes.Passes);
        Assert.Equal(0, stage.Renderer.LastDrawCalls);
    }

    [Fact]
    public void WithAPose_TheBodyIsDrawnInOneCall()
    {
        FigureStage stage = new();

        Assert.True(stage.Frame(FigureStage.Request(Actor)));

        Assert.Equal([FigureStage.Body], stage.Drawn);
        Assert.Equal(1, stage.Renderer.LastDrawCalls);
        Assert.Equal([false], stage.Meshes.Passes);
        Assert.Equal(0, stage.Meshes.Open);
        Assert.Empty(stage.Log);
    }

    [Fact]
    public void Preload_RequestsThePlayersBody()
    {
        FigureStage stage = new();

        stage.Renderer.Preload();

        Assert.Equal([HumanFigure.PlayerModelPath], stage.Meshes.Requests);
        Assert.Empty(stage.Meshes.Passes);
    }

    [Fact]
    public void Dispose_DisposesTheMeshesOnceAndNothingIsDrawnAfterIt()
    {
        FigureStage stage = new();
        stage.Poses.Advance(Actor);

        stage.Renderer.Dispose();
        stage.Renderer.Dispose();
        stage.Renderer.BeginFrame();

        Assert.Equal(1, stage.Meshes.Disposals);
        Assert.False(stage.Draw(FigureStage.Request(Actor)));
        Assert.Empty(stage.Meshes.Passes);
    }

    // The public constructor has no loader: everything stays loading, so a solved actor is not drawn.
    [Fact]
    public void WithThePublicConstructor_ASolvedActorIsAcceptedAndNotYetDrawn()
    {
        StandInActorPoses poses = new();
        poses.Advance(Actor);
        using FigureRenderer renderer = new(new StandInEquipmentCatalog(), poses, _ => { });
        renderer.Preload();
        renderer.BeginFrame();
        Matrix4 identity = Matrix4.Identity;
        FigureRequest request = FigureStage.Request(Actor, new(FigureStage.Sword, Body: FigureStage.Cuirass), silhouette: true);

        Assert.True(renderer.Draw(null!, in identity, in identity, Vector3.Zero, in request));

        Assert.Equal(0, renderer.LastDrawCalls);
        Assert.False(renderer.TryAppendBounds(Actor, [], out _));
    }
}
