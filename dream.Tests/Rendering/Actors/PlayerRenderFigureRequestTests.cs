using System.Text.RegularExpressions;
using OpenTK.Mathematics;
using Xunit;
using Dream.Client.Presentation;
using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Rendering.Outfit;
using Dream.Simulation.Players;
using Dream.Simulation.World;
using Dream.Tests.Integration;
using Dream.Tests.Utilities;

namespace Dream.Tests.Rendering.Actors;

// With the new figure both player renderers hand a request to the one figure renderer. Their Draw runs
// here with a recorder in that renderer's place, so it needs no GL context.
public class PlayerRenderFigureRequestTests
{
    private static readonly Vector3 Eye = new(0f, 2f, 0f);
    private static readonly PlayerEquipmentVisuals Gear =
        PlayerEquipmentVisuals.Parse("held.weapon.sword||worn.body.plate-cuirass");

    [Fact]
    public void TheLocalPlayer_IsHandedOverOnceForEachDraw_WithWhatItShows()
    {
        FigureRecorder figures = new();
        LocalPlayerRenderer renderer = figures.Local();
        renderer.SetFrameInputs(new LocalPlayerFrameInputs(Gear, true, 0f, false, 0, 0));
        renderer.HeldLightActorId = 41;

        DrawLocal(renderer, silhouette: true);
        DrawLocal(renderer, silhouette: false);

        FigureRequest expected = new(
            new ActorKey(ActorKind.LocalPlayer, 0), null, HumanFigure.PlayerModelPath, Gear, 41, true,
            Vector3.Zero, Vector3.Zero);
        Assert.Equal([expected, expected with { Silhouette = false }], figures.Requests);
    }

    [Fact]
    public void TheNewFigure_LeavesNothingOfTheOldLocalOneBehind()
    {
        FigureRecorder figures = new();
        LocalPlayerRenderer renderer = figures.Local();
        renderer.SetFrameInputs(new LocalPlayerFrameInputs(Gear, true, 0f, false, 0, 0));

        DrawLocal(renderer, silhouette: false);

        Assert.Single(figures.Requests);
        Assert.False(renderer.TryGetHeldFlameModelPoint(out _));
        Assert.False(renderer.TryAppendDrawnEquipmentCorners([], out _));
        Assert.Null(renderer.LastAnimationFrame);
    }

    [Fact]
    public void ADisposedRenderer_HandsOverNothing()
    {
        FigureRecorder figures = new();
        LocalPlayerRenderer local = figures.Local();
        DrawLocal(local, silhouette: false);
        Assert.Single(figures.Requests);
        local.Dispose();
        figures.Requests.Clear();

        DrawLocal(local, silhouette: false);

        Assert.Empty(figures.Requests);
    }

    [Fact]
    public void EachVisibleRemotePlayer_IsHandedOver_WithItsIdentityGearAndShadowOwner()
    {
        FigureRecorder figures = new();
        RemotePlayerRenderer renderer = figures.Remote();
        List<RemotePlayerPresentationState> players =
        [
            Remote(3, "a", 5f) with { Equipment = Gear },
            Remote(4, "b", 8f),
            Remote(5, "too far", WorldVisibility.MaxRenderDistance + 1f),
            Remote(6, "dying", 6f) with { IsAlive = false, DeathAgeSeconds = 1f },
            Remote(7, "gone", 6f) with { IsAlive = false, DeathAgeSeconds = RemotePlayerRenderer.DeathLingerSeconds }
        ];

        RemotePlayerRenderStats stats = renderer.Draw(new Camera(Eye), players, 0.016f);

        Assert.Equal(
            [Expected(3, "a", Gear), Expected(4, "b", default), Expected(6, "dying", default)],
            figures.Requests);
        Assert.Equal(new RemotePlayerRenderStats(5, 3, 3, 3), stats);
    }

    [Fact]
    public void TheStatistics_CountOnlyTheFiguresThatWereDrawn()
    {
        FigureRecorder figures = new() { Draws = false };
        RemotePlayerRenderer renderer = figures.Remote();

        RemotePlayerRenderStats stats = renderer.Draw(new Camera(Eye), [Remote(3, "a", 5f)], 0.016f);

        Assert.Single(figures.Requests);
        Assert.Equal(new RemotePlayerRenderStats(1, 1, 1, 0), stats);
    }

    [Fact]
    public void LocalAndRemotePlayers_DifferOnlyInSilhouetteAndShadowOwner_BesidesWhoTheyAre()
    {
        FigureRecorder figures = new();
        LocalPlayerRenderer local = figures.Local();
        local.SetFrameInputs(new LocalPlayerFrameInputs(Gear, true, 0f, false, 0, 0));
        local.HeldLightActorId = 2;

        DrawLocal(local, silhouette: true);
        figures.Remote().Draw(new Camera(Eye), [Remote(3, "a", 5f) with { Equipment = Gear }], 0.016f);

        Assert.Equal(2, figures.Requests.Count);
        FigureRequest mine = figures.Requests[0];
        FigureRequest theirs = figures.Requests[1];
        Assert.Equal(
            theirs,
            mine with { Actor = theirs.Actor, Identity = theirs.Identity, Silhouette = false, ShadowOwnerId = 3 });
    }

    [Fact]
    public void AWarmFrameOfEightPlayers_AllocatesNothing()
    {
        FigureRecorder figures = new();
        LocalPlayerRenderer local = figures.Local();
        RemotePlayerRenderer remote = figures.Remote();
        Camera camera = new(Eye);
        List<RemotePlayerPresentationState> players = [];
        for (int i = 1; i <= 7; i++)
        {
            players.Add(Remote(i, $"session-{i}", 4f + i));
        }

        void Frame()
        {
            figures.Requests.Clear();
            local.Draw(new LocalPlayerPresentationState(Eye, -Vector3.UnitZ, false), camera, 0.016f);
            remote.Draw(camera, players, 0.016f);
        }

        Frame();
        long bytes = AllocationAssert.AtMost(0, Frame);

        Assert.Equal(0, bytes);
        Assert.Equal(8, figures.Requests.Count);
    }

    // Render needs a GL context, so how it takes a request is read from the source.
    [Fact]
    public void Render_HandsARequestToTheFigureRenderer_WithTheEnemyShaderAndTheCamera()
    {
        string render = Source("dream", "Rendering", "Core", "Render.cs");

        Assert.Matches(
            @"_figureRenderer\.Draw\(\s*GetShader\(""enemy""\),\s*camera\.GetViewMatrix\(\),\s*_projection,\s*camera\.Position,\s*in request\)",
            render);
        Assert.Matches(@"void ForgetFigure\(ActorKey actor\) => _figureRenderer\.Forget\(actor\);", render);
    }

    [Fact]
    public void TheScene_BeginsTheFiguresFrame_BeforeTheShadowsAndOnlyForTheNewFigure()
    {
        string scene = Source("dream", "Client", "Scenes", "PlayScene.Render.cs");

        Match begin = Regex.Match(scene, @"if \(FigureSwitch\.UseNew\)\s*\{\s*_render\.Figures\.BeginFrame\(\);\s*\}");
        Assert.True(begin.Success, "no frame of the new figure is begun");
        Assert.True(begin.Index < scene.IndexOf("_render.PrepareShadows(", StringComparison.Ordinal));
    }

    [Fact]
    public void FirstPerson_DrawsNoLocalFigure_ThoughItsMotionAdvances()
    {
        string scene = Source("dream", "Client", "Scenes", "PlayScene.Render.cs");

        Assert.Matches(
            @"if \(_settings\.CameraViewMode != CameraViewMode\.FirstPerson\)\s*\{[^{}]*_render\.LocalPlayers\.Draw\(",
            scene);
        Assert.Matches(@"(?m)^ {8}AdvanceActorMotion\(", scene);
    }

    [Fact]
    public void ClipsAndStandInsStillLoading_HoldTheWorldBack_OnlyForTheNewFigure()
    {
        string scene = Source("dream", "Client", "Scenes", "PlayScene.Render.cs");

        Assert.Matches(
            @"_readiness\.ObserveFrame\(\s*ModelAssets\.PendingCount \+ \(FigureSwitch\.UseNew \? _render\.ActorMotion\.PendingClips \+ _render\.Figures\.PendingStandIns : 0\),",
            scene);
    }

    private static FigureRequest Expected(int actorId, string session, PlayerEquipmentVisuals gear) => new(
        new ActorKey(ActorKind.RemotePlayer, actorId), session, HumanFigure.PlayerModelPath, gear, actorId, false,
        Vector3.Zero, Vector3.Zero);

    private static void DrawLocal(LocalPlayerRenderer renderer, bool silhouette) =>
        renderer.Draw(
            new LocalPlayerPresentationState(Eye, -Vector3.UnitZ, false), new Camera(Eye), 0.016f, silhouette);

    private static RemotePlayerPresentationState Remote(int actorId, string session, float distance) => new(
        actorId,
        session,
        session,
        new InterpolatedActorPose(Eye + new Vector3(0f, 0f, -distance), -Vector3.UnitZ),
        100,
        100,
        true);

    private static string Source(params string[] parts) =>
        Regex.Replace(File.ReadAllText(Path.Combine([RepoRoot.Find(), .. parts])), @"//[^\r\n]*", string.Empty);
}

// Stands where the figure renderer is: it keeps what it is handed and what it is told to forget.
internal sealed class FigureRecorder
{
    public List<FigureRequest> Requests { get; } = new(32);

    public List<ActorKey> Forgotten { get; } = new(32);

    public bool Draws { get; init; } = true;

    public LocalPlayerRenderer Local() => new(null!, newFigure: true, HandOver);

    public RemotePlayerRenderer Remote() => new(null!, newFigure: true, HandOver, Forgotten.Add);

    private bool HandOver(Camera camera, in FigureRequest request)
    {
        Requests.Add(request);
        return Draws;
    }
}
