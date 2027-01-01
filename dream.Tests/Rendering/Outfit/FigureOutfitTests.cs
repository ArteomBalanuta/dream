using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Rendering.Core;
using Dream.Simulation.Inventory;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.Outfit;

public class FigureOutfitTests
{
    private const BodyRegions Covered = BodyRegions.Chest | BodyRegions.Belly;

    private static readonly ActorKey Actor = FigureStage.Actor;
    private static readonly PlayerEquipmentVisuals Armed = new(FigureStage.Sword, Body: FigureStage.Cuirass);

    [Theory]
    [InlineData(AsyncResourceState.Pending)]
    [InlineData(AsyncResourceState.NotRequested)]
    public void ABodyStillLoading_HidesTheWholeActorButItsGearLoads(AsyncResourceState state)
    {
        FigureStage stage = new();
        stage.Meshes.Set(FigureStage.Body, state);

        Assert.True(stage.Frame(FigureStage.Request(Actor, Armed)));

        Assert.Empty(stage.Meshes.Draws);
        Assert.Equal(0, stage.Renderer.LastDrawCalls);
        Assert.False(stage.Renderer.TryAppendBounds(Actor, [], out _));
        Assert.False(stage.Renderer.TryGetAnimation(Actor, out _));
        Assert.Contains(FigureStage.PathOf(FigureStage.Sword), stage.Meshes.Requests);
        Assert.Contains(FigureStage.PathOf(FigureStage.Cuirass), stage.Meshes.Requests);
    }

    [Fact]
    public void AFailedBody_IsTheMannequinWithTheSameGear()
    {
        FigureStage stage = new();
        stage.Meshes.Set(FigureStage.Body, AsyncResourceState.Failed);

        stage.Frame(FigureStage.Request(Actor, Armed));

        Assert.Equal(["mannequin", FigureStage.PathOf(FigureStage.Cuirass), FigureStage.PathOf(FigureStage.Sword)], stage.Drawn);
    }

    [Fact]
    public void LoadedGear_IsDrawnAsBodyThenWornThenHeld_AndHidesTheBodyItCovers()
    {
        FigureStage stage = new();

        stage.Frame(FigureStage.Request(Actor, Armed));

        Assert.Equal([FigureStage.Body, FigureStage.PathOf(FigureStage.Cuirass), FigureStage.PathOf(FigureStage.Sword)], stage.Drawn);
        Assert.Equal([Covered, BodyRegions.None, BodyRegions.None], stage.Meshes.Draws.Select(draw => draw.Hidden));
        Assert.Equal(3, stage.Renderer.LastDrawCalls);
    }

    [Theory]
    [InlineData(AsyncResourceState.Pending)]
    [InlineData(AsyncResourceState.Failed)]
    [InlineData(AsyncResourceState.Disposed)]
    public void AnItemWithoutItsModel_IsItsStandInAndHidesNothing(AsyncResourceState state)
    {
        FigureStage stage = new();
        stage.Meshes.Set(FigureStage.PathOf(FigureStage.Cuirass), state);

        stage.Frame(FigureStage.Request(Actor, new(Body: FigureStage.Cuirass)));

        Assert.Equal([FigureStage.Body, "standin:" + FigureStage.Cuirass], stage.Drawn);
        Assert.Equal(BodyRegions.None, stage.Meshes.Draws[0].Hidden);
        Assert.Empty(stage.Log);
    }

    [Fact]
    public void AModelThatArrives_TakesTheStandInsPlaceWithoutAChangeOfEquipment()
    {
        FigureStage stage = new();
        stage.Meshes.Set(FigureStage.PathOf(FigureStage.Cuirass), AsyncResourceState.Pending);
        stage.Frame(FigureStage.Request(Actor, Armed));
        Assert.Contains("standin:" + FigureStage.Cuirass, stage.Drawn);

        stage.Meshes.Set(FigureStage.PathOf(FigureStage.Cuirass), AsyncResourceState.Ready);
        stage.Frame(FigureStage.Request(Actor, Armed));

        Assert.Equal([FigureStage.Body, FigureStage.PathOf(FigureStage.Cuirass), FigureStage.PathOf(FigureStage.Sword)], stage.Drawn);
        Assert.Equal(Covered, stage.Meshes.Draws[0].Hidden);
    }

    [Fact]
    public void ItemsWithoutAFileAndUnknownIds_AreStandInsAndRequestNothing()
    {
        FigureStage stage = new();
        PlayerEquipmentVisuals shown = new(OffHand: "held.no-such-thing", Feet: FigureStage.Boots, Head: "worn.head.no-such-thing");

        stage.Frame(FigureStage.Request(Actor, shown));

        Assert.Equal([FigureStage.Body, "standin:worn.head.leather-cap", "standin:" + FigureStage.Boots, "standin:held.generic"], stage.Drawn);
        Assert.All(stage.Meshes.Requests, path => Assert.Equal(FigureStage.Body, path));
    }

    [Fact]
    public void EveryDrawnSlot_GivesAMesh()
    {
        FigureStage stage = new();
        PlayerEquipmentVisuals shown = new(
            FigureStage.Sword, FigureStage.Kite, FigureStage.Helm, FigureStage.Cuirass, FigureStage.Gauntlets,
            FigureStage.Boots, "worn.legs.chain-chausses", "worn.back.travel-cloak", "worn.companion.ember-wisp");

        stage.Frame(FigureStage.Request(Actor, shown));

        Assert.Equal(10, stage.Renderer.LastDrawCalls);
        Assert.Equal(10, stage.Drawn.Distinct().Count());
    }

    [Fact]
    public void AChangedOutfit_IsResolvedAgain()
    {
        FigureStage stage = new();
        stage.Frame(FigureStage.Request(Actor, Armed));

        stage.Frame(FigureStage.Request(Actor, new(Head: FigureStage.Helm)));

        Assert.Equal([FigureStage.Body, FigureStage.PathOf(FigureStage.Helm)], stage.Drawn);
        Assert.Equal(BodyRegions.Scalp, stage.Meshes.Draws[0].Hidden);
    }

    [Fact]
    public void AForgottenActor_AndAReusedIdentity_StartFromTheirOwnEquipment()
    {
        FigureStage stage = new();
        stage.Frame(FigureStage.Request(Actor, Armed));

        stage.Renderer.Forget(Actor);
        Assert.False(stage.Renderer.TryAppendBounds(Actor, [], out _));
        stage.Frame(FigureStage.Request(Actor));
        Assert.Equal([FigureStage.Body], stage.Drawn);

        stage.Frame(FigureStage.Request(Actor, Armed));
        stage.Frame(FigureStage.Request(Actor, identity: "another"));
        Assert.Equal([FigureStage.Body], stage.Drawn);
        Assert.Equal(BodyRegions.None, stage.Meshes.Draws[0].Hidden);
    }

    [Fact]
    public void GearTakesItsTint_AndTheBodyNone()
    {
        EquipmentTint tint = EquipmentTintCatalog.TintFor(EquipmentTier.Rare);
        EquipmentItem tinted = new()
        {
            Index = 0,
            VisualId = "worn.body.tinted",
            Slot = EquipmentSlot.Body,
            Form = EquipmentForm.Parts,
            PartsId = "worn.body.tinted",
            Tier = EquipmentTier.Rare,
            Tint = tint,
        };
        FigureStage stage = new(tinted);

        stage.Frame(FigureStage.Request(Actor, new(Body: "worn.body.tinted")));

        Assert.Equal([EquipmentTint.Neutral, tint], stage.Meshes.Draws.Select(draw => draw.Tint));
    }

    [Fact]
    public void TheHitFlashAndTheRim_ApplyToBodyAndGear()
    {
        FigureStage stage = new();
        Vector3 rim = new(.1f, .2f, .3f), eye = new(4f, 5f, 6f);
        stage.Poses.Advance(Actor);
        FigureStage.Pose(stage.Poses.Solved(Actor), Vector3.Zero, Matrix4.Identity, hitFlash: .5f);
        stage.Renderer.BeginFrame();

        stage.Draw(FigureStage.Request(Actor, Armed, rim: rim, rimEye: eye));

        Assert.Equal(3, stage.Meshes.Draws.Count);
        Assert.All(stage.Meshes.Draws, draw =>
        {
            Assert.Equal(new Vector3(.45f, -.275f, -.275f), draw.TintOffset);
            Assert.Equal(rim, draw.Rim);
            Assert.Equal(eye, draw.RimEye);
        });
    }

    [Fact]
    public void TheSilhouette_DrawsAllMeshesFirstAndDoesNotCount()
    {
        FigureStage stage = new();

        stage.Frame(FigureStage.Request(Actor, Armed, silhouette: true, rim: Vector3.One));

        Assert.Equal([true, false], stage.Meshes.Passes);
        Assert.Equal(6, stage.Meshes.Draws.Count);
        Assert.All(stage.Meshes.Draws.Take(3), draw =>
        {
            Assert.True(draw.Silhouette);
            Assert.Equal(new Vector3(.5f, 2f, 6f), draw.TintOffset);
            Assert.Equal(Vector3.Zero, draw.Rim);
        });
        Assert.Equal(Covered, stage.Meshes.Draws[0].Hidden);
        Assert.Equal(3, stage.Renderer.LastDrawCalls);
        Assert.Equal(0, stage.Meshes.Open);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ADrawThatThrows_StillEndsItsPass(bool silhouette)
    {
        FigureStage stage = new();
        stage.Meshes.ThrowOnDraw = true;

        Assert.Throws<InvalidOperationException>(() => stage.Frame(FigureStage.Request(Actor, silhouette: silhouette)));

        Assert.Equal(0, stage.Meshes.Open);
    }

    [Fact]
    public void BodyAndWornShareThePalette_OfTheActorsOwnPose()
    {
        FigureStage stage = new();
        ActorKey other = new(ActorKind.LocalPlayer, 0);
        stage.Poses.Advance(Actor, other);
        Matrix4 model = Matrix4.CreateTranslation(3f, 0f, 1f);
        FigureStage.Pose(stage.Poses.Solved(Actor), new(1f, 0f, 0f), model);
        FigureStage.Pose(stage.Poses.Solved(other), new(0f, 2f, 0f), Matrix4.Identity);
        stage.Renderer.BeginFrame();

        stage.Draw(FigureStage.Request(Actor, new(Body: FigureStage.Cuirass)));
        stage.Draw(FigureStage.Request(other));

        Assert.Equal(2, stage.Meshes.Palettes.Count);
        Assert.Equal(HumanJoints.Count, stage.Meshes.Palettes[0].Length);
        Assert.All(stage.Meshes.Palettes[0], joint => AssertNear(Matrix4.CreateTranslation(1f, 0f, 0f), joint));
        Assert.All(stage.Meshes.Palettes[1], joint => AssertNear(Matrix4.CreateTranslation(0f, 2f, 0f), joint));
        Assert.Equal(model, stage.Meshes.Draws[0].Model);
        Assert.Equal(model, stage.Meshes.Draws[1].Model);
    }

    [Fact]
    public void ThePalette_FollowsThePoseFromFrameToFrame()
    {
        FigureStage stage = new();
        for (int frame = 1; frame <= 2; frame++)
        {
            stage.Poses.Advance(Actor);
            FigureStage.Pose(stage.Poses.Solved(Actor), new(frame, 0f, 0f), Matrix4.Identity);
            stage.Renderer.BeginFrame();
            stage.Meshes.ClearRecords();

            stage.Draw(FigureStage.Request(Actor));

            AssertNear(Matrix4.CreateTranslation(frame, 0f, 0f), stage.Meshes.Palettes[0][5]);
        }
    }

    private static void AssertNear(Matrix4 expected, Matrix4 actual)
    {
        Assert.True((expected.Row3 - actual.Row3).Length < 1e-5f && expected.Row0 == actual.Row0, $"{actual}");
    }
}
