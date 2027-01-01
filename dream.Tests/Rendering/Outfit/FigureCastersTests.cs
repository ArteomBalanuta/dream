using Dream.Assets;
using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Rendering.Core;
using Dream.Rendering.Shadows;
using Dream.Tests.Support;
using Dream.Tests.Utilities;
using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.Outfit;

// The caster pass sets the light's matrices on the depth program, so these need a hidden context.
[Collection(RenderThreadAffinityCollection.Name)]
public class FigureCastersTests
{
    private static readonly ActorKey Actor = FigureStage.Actor;
    private static readonly PlayerEquipmentVisuals Armed = new(FigureStage.Sword, Body: FigureStage.Cuirass);

    [GlFact]
    public void TheShadow_HasTheMeshesMaskMatricesAndPaletteOfTheVisiblePass() => Run((stage, depth) =>
    {
        stage.Poses.Advance(Actor);
        FigureStage.Pose(stage.Poses.Solved(Actor), new(.5f, 0f, 0f), Matrix4.CreateTranslation(1f, 0f, 0f));
        stage.Renderer.BeginFrame();
        stage.Draw(FigureStage.Request(Actor, Armed, silhouette: true));
        List<MeshDraw> visible = stage.Meshes.Draws.Where(draw => !draw.Silhouette).ToList();

        // The next frame begins before the shadows are drawn.
        stage.Renderer.BeginFrame();
        Matrix4 view = Matrix4.CreateTranslation(0f, 0f, -5f);
        Cast(stage, depth, view);

        Assert.Equal(visible.Select(draw => new DepthDraw(draw.Mesh, draw.Model, draw.Hidden)), stage.Meshes.DepthDraws);
        Assert.Equal(stage.Meshes.Palettes[^1], Assert.Single(stage.Meshes.DepthPalettes));
        Assert.Equal(0, stage.Meshes.Open);
        float[] set = new float[16];
        GL.GetUniform(depth.Handle, GL.GetUniformLocation(depth.Handle, "view"), set);
        Assert.Equal(-5f, set[14]);
    });

    [GlFact]
    public void TheCarrierOfTheLight_IsLeftOut() => Run((stage, depth) =>
    {
        ActorKey other = new(ActorKind.LocalPlayer, 0);
        stage.Poses.Advance(Actor, other);
        stage.Renderer.BeginFrame();
        stage.Draw(FigureStage.Request(Actor, Armed, owner: 7));
        stage.Draw(FigureStage.Request(other, owner: 3));

        Cast(stage, depth, excludeOwner: 7);
        Assert.Equal([FigureStage.Body], stage.Meshes.DepthDraws.Select(draw => draw.Mesh));

        stage.Meshes.ClearRecords();
        Cast(stage, depth, excludeOwner: 0);
        Assert.Equal(4, stage.Meshes.DepthDraws.Count);
    });

    [GlFact]
    public void AFigureOutsideTheView_IsNotDrawn() => Run((stage, depth) =>
    {
        stage.Poses.Advance(Actor);
        FigureStage.Pose(stage.Poses.Solved(Actor), Vector3.Zero, Matrix4.CreateTranslation(500f, 0f, 0f));
        stage.Renderer.BeginFrame();
        stage.Draw(FigureStage.Request(Actor));

        Cast(stage, depth);

        Assert.Empty(stage.Meshes.DepthDraws);
    });

    [GlFact]
    public void ForgetANewIdentityAndClearCasters_DropTheRecord() => Run((stage, depth) =>
    {
        stage.Frame(FigureStage.Request(Actor, Armed));
        stage.Renderer.Forget(Actor);
        Cast(stage, depth);
        Assert.Empty(stage.Meshes.DepthDraws);

        stage.Frame(FigureStage.Request(Actor, Armed));
        stage.Meshes.Set(FigureStage.Body, AsyncResourceState.Pending);
        stage.Frame(FigureStage.Request(Actor, identity: "another"));
        Cast(stage, depth);
        Assert.Empty(stage.Meshes.DepthDraws);

        stage.Meshes.Set(FigureStage.Body, AsyncResourceState.Ready);
        stage.Frame(FigureStage.Request(Actor));
        stage.Renderer.ClearCasters();
        Cast(stage, depth);
        Assert.Empty(stage.Meshes.DepthDraws);
    });

    [GlFact]
    public void AFigureDrawnTwice_CastsOnce() => Run((stage, depth) =>
    {
        stage.Frame(FigureStage.Request(Actor));
        stage.Draw(FigureStage.Request(Actor));

        Cast(stage, depth);

        Assert.Single(stage.Meshes.DepthDraws);
    });

    [GlFact]
    public void MoreThanSixtyFourFigures_AllCast() => Run((stage, depth) =>
    {
        ActorKey[] actors = [.. Enumerable.Range(1, 70).Select(id => new ActorKey(ActorKind.RemotePlayer, id))];
        stage.Poses.Advance(actors);
        stage.Renderer.BeginFrame();
        foreach (ActorKey actor in actors)
        {
            stage.Draw(FigureStage.Request(actor));
        }

        Cast(stage, depth);

        Assert.Equal(70, stage.Meshes.DepthDraws.Count);
    });

    [GlFact]
    public void WithShadowsOff_NothingIsRecorded() => Run((stage, depth) =>
    {
        stage.Renderer.RecordsShadows = false;
        stage.Frame(FigureStage.Request(Actor, Armed));

        Cast(stage, depth);

        Assert.Empty(stage.Meshes.DepthDraws);
    });

    [GlFact]
    public void ADepthDrawThatThrows_StillEndsItsPass() => Run((stage, depth) =>
    {
        stage.Frame(FigureStage.Request(Actor));
        stage.Meshes.ThrowOnDraw = true;

        Assert.Throws<InvalidOperationException>(() => Cast(stage, depth));

        Assert.Equal(0, stage.Meshes.Open);
    });

    [GlFact]
    public void TheCasterPass_AllocatesNothing() => Run((stage, depth) =>
    {
        stage.Frame(FigureStage.Request(Actor, Armed));
        stage.Meshes.Recording = false;
        ShadowCasterView view = View(Matrix4.Identity, 0);

        AllocationAssert.AtMost(0, () => stage.Renderer.DrawCasters(depth, in view));
    });

    private static void Cast(FigureStage stage, Shader depth, Matrix4? view = null, int excludeOwner = 0)
    {
        ShadowCasterView casterView = View(view ?? Matrix4.Identity, excludeOwner);
        stage.Renderer.DrawCasters(depth, in casterView);
    }

    // A box of 200 units around the origin.
    private static ShadowCasterView View(Matrix4 view, int excludeOwner)
    {
        Matrix4 projection = Matrix4.CreateOrthographic(200f, 200f, -100f, 100f);
        ViewFrustum frustum = ViewFrustum.FromViewProjection(projection);
        return new ShadowCasterView(in view, in projection, in frustum, Vector3.Zero, excludeOwner);
    }

    private static void Run(Action<FigureStage, Shader> test) => HiddenGlContext.Run(() =>
    {
        using Shader depth = new(AssetPaths.Shader("cubeVertex.glsl"), AssetPaths.Shader("depthFragment.glsl"));
        test(new FigureStage(), depth);
    });
}
