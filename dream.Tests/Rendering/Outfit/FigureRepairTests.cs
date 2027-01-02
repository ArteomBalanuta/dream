using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Rendering.Core;
using Dream.Rendering.Outfit;
using Dream.Rendering.Shadows;
using Dream.Tests.Support;
using Dream.Tests.Utilities;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.Outfit;

// What the renderer does when a pass cannot begin, whom it gives a flame point, and what it preloads.
[Collection(RenderThreadAffinityCollection.Name)]
public class FigureRepairTests
{
    private static readonly ActorKey Actor = FigureStage.Actor;
    private static readonly ActorKey Other = new(ActorKind.RemotePlayer, 8);
    private static readonly PlayerEquipmentVisuals Torch = new(OffHand: FigureStage.Torch);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ABeginThatThrows_LeavesTheNextFigureDrawable(bool silhouette)
    {
        FigureStage stage = new();
        stage.Poses.Advance(Actor, Other);
        stage.Renderer.BeginFrame();
        stage.Meshes.ThrowOnBegin = true;

        Assert.Throws<InvalidOperationException>(() => stage.Draw(FigureStage.Request(Actor, silhouette: silhouette)));

        Assert.Equal(0, stage.Meshes.Open);
        stage.Meshes.ThrowOnBegin = false;
        Assert.True(stage.Draw(FigureStage.Request(Other)));
        Assert.Equal(0, stage.Meshes.Open);
    }

    // The caster pass sets the light's matrices on the depth program, so this one needs a context.
    [GlFact]
    public void ADepthBeginThatThrows_LeavesTheNextPassDrawable() => ActorGlRig.Run(rig =>
    {
        FigureStage stage = new();
        stage.Renderer.RecordsShadows = true;
        stage.Frame(FigureStage.Request(Actor));
        stage.Meshes.ThrowOnBegin = true;

        Assert.Throws<InvalidOperationException>(() => Cast(stage, rig.DepthShader));

        Assert.Equal(0, stage.Meshes.Open);
        stage.Meshes.ThrowOnBegin = false;
        Cast(stage, rig.DepthShader);
        Assert.Single(stage.Meshes.DepthDraws);
        Assert.Equal(0, stage.Meshes.Open);
    });

    [Fact]
    public void AnotherIdentity_GetsNoFlamePoint()
    {
        FigureStage stage = new();
        stage.Frame(FigureStage.Request(Actor, Torch, identity: "first"));

        Assert.True(stage.Renderer.TryGetFlamePoint(Actor, "first", Torch, out _));
        Assert.False(stage.Renderer.TryGetFlamePoint(Actor, "second", Torch, out Vector3 point));
        Assert.Equal(Vector3.Zero, point);
    }

    // The local player is drawn without an identity and asked for by session, before its first draw too.
    [Fact]
    public void ANullIdentityOrAnActorNotDrawnYet_KeepsItsFlamePoint()
    {
        FigureStage stage = new();
        stage.Poses.Advance(Actor);

        Assert.True(stage.Renderer.TryGetFlamePoint(Actor, "session", Torch, out _));

        stage.Renderer.BeginFrame();
        stage.Draw(new FigureRequest(Actor, null, FigureStage.Body, Torch, 0, false, Vector3.Zero, Vector3.Zero));

        Assert.True(stage.Renderer.TryGetFlamePoint(Actor, "session", Torch, out _));
        Assert.True(stage.Renderer.TryGetFlamePoint(Actor, null, Torch, out _));

        stage.Draw(FigureStage.Request(Actor, Torch, identity: "first"));

        Assert.True(stage.Renderer.TryGetFlamePoint(Actor, null, Torch, out _));
    }

    // What is drawn is the form without a model, so that is what has to be built.
    [Fact]
    public void Preload_AsksForTheMannequinAndTheFormWithoutAModelOfEveryItem()
    {
        FigureStage stage = new();

        stage.Renderer.Preload();

        Assert.Equal(
            [null, .. stage.Catalog.Items.Select(item => stage.Catalog.WithoutModel(item))],
            stage.Meshes.Preloaded);
    }

    [Fact]
    public void ThePendingStandIns_AreThoseOfTheMeshes_AndNoneOnceDisposed()
    {
        FigureStage stage = new();
        stage.Meshes.PendingStandIns = 3;

        Assert.Equal(3, stage.Renderer.PendingStandIns);
        stage.Renderer.Dispose();

        Assert.Equal(0, stage.Renderer.PendingStandIns);
    }

    private static void Cast(FigureStage stage, Shader depth)
    {
        Matrix4 view = Matrix4.Identity;
        Matrix4 projection = Matrix4.CreateOrthographic(200f, 200f, -100f, 100f);
        ViewFrustum frustum = ViewFrustum.FromViewProjection(projection);
        ShadowCasterView caster = new(in view, in projection, in frustum, Vector3.Zero, 0);
        stage.Renderer.DrawCasters(depth, in caster);
    }
}
