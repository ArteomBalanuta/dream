using Dream.Application;
using Dream.Client.Presentation;
using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Rendering.Core;
using Dream.Rendering.Outfit;
using Dream.Rendering.Shadows;
using Dream.Rendering.Sky;
using Dream.Simulation.Enemies;
using Dream.Simulation.Players;
using Dream.Tests.Support;
using Dream.Tests.Utilities;
using OpenTK.Graphics.OpenGL4;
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

// The same promise for a whole fight, on the game's own Render: eight geared players and twenty enemies, with the
// casters of the last frame drawn into the shadow maps of a full camp and without.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class FigureCampAllocationTests
{
    private const int Enemies = 20;
    private const int Frames = 600;

    // The runtime may still be moving a method up a tier in the first window. An allocation made every frame is in
    // all of them.
    private const int Windows = 4;

    [GlTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void EightPlayersAndTwentyEnemies_AllocateNothing(bool shadowPasses) => HiddenGlContext.Run(() =>
    {
        try
        {
            using FigureCamp camp = new();
            Render render = camp.Render;

            // As the game hands them over: the registry's own list behind its read-only interface.
            List<EnemyActor> list = [.. Enumerable.Range(0, Enemies).Select(Enemy)];
            IReadOnlyList<EnemyActor> enemies = list;

            void Frame()
            {
                if (shadowPasses)
                {
                    DrawShadows();
                }

                camp.DrawPlayers();
                render.Enemies.Draw(camp.Camera, enemies, FigureCamp.Seconds, showCollisionGeometry: false);
            }

            void DrawShadows()
            {
                ShadowMapTargets targets = render.ShadowTargets!;
                Shader depth = render.GetShader(Render.ShadowDepthShaderName);
                for (int view = 0; view < camp.Views.Length; view++)
                {
                    FigureCamp.Bind(targets, view);
                    render.Figures.DrawCasters(depth, in camp.Views[view]);
                    render.Enemies.DrawCasters(in camp.Views[view]);
                }

                targets.End();
            }

            camp.Load(Frame);
            camp.AssertEveryPlayerIsDrawn();

            // The measured loop holds the enemies and the casters, or it proves less than it says.
            int sun = render.Enemies.DrawCasters(in camp.Views[0]);
            Assert.Equal(Enemies, sun);
            Assert.True(camp.FigureCasterDraws(0) >= FigureCamp.Players * FigureCamp.Pieces, "the players cast no sun shadow");
            Assert.True(Enumerable.Range(1, camp.Views.Length - 1).Sum(camp.FigureCasterDraws) > 0, "no fire sees a player");
            render.ShadowTargets!.End();

            for (int i = 0; i < 120; i++)
            {
                Frame();
            }

            long least = long.MaxValue;
            for (int window = 0; window < Windows && least != 0; window++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < Frames; i++)
                {
                    Frame();
                }

                least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
            }

            Assert.True(least == 0, $"{least} bytes in {Frames} frames, shadow passes {shadowPasses}");
            Assert.Equal(ErrorCode.NoError, GL.GetError());
        }
        finally
        {
            ModelAssets.DisposeAll();
        }
    });

    // Rings around the players, of every kind of enemy there is.
    private static EnemyActor Enemy(int index)
    {
        string?[] looks = [null, EnemyVisualCatalog.DireWolfKey, EnemyVisualCatalog.HoundKey, EnemyVisualCatalog.SkeletonKey];
        float angle = index * MathHelper.TwoPi / Enemies;
        Vector3 place = FigureCamp.Focus + (new Vector3(MathF.Cos(angle), 0f, MathF.Sin(angle)) * (2.5f + (index % 2)));
        EnemyCombatant combatant = new(() => place, actorId: 100 + index, maxHealth: 80);
        return new EnemyActor(
            combatant, place, aggroRange: 5f, attackRange: 1.25f, moveSpeed: 3f, visualKey: looks[index % looks.Length]);
    }
}

// Eight players in plate with sword and shield, handed to the game's Render as its player renderers do it, and the
// views of a full camp: the sun and four fires.
internal sealed class FigureCamp : IDisposable
{
    internal const int Players = 8;
    internal const int Pieces = 9;          // the body and the eight items
    internal const float Seconds = 1f / 60f;
    private const int Fires = 4;

    internal static readonly Vector3 Focus = new(5f, 1.5f, 5f);

    internal static readonly PlayerEquipmentVisuals Plate = new(
        "held.weapon.sword", "held.shield.kite", "worn.head.greathelm", "worn.body.plate-cuirass",
        "worn.hands.plate-gauntlets", "worn.feet.plate-sabatons", "worn.legs.plate-greaves", "worn.back.grave-mantle");

    private readonly ActorMotionInputs[] _inputs;

    internal FigureCamp(int players = Players)
    {
        Render = new Render(new GameSettings(new Vector2i(1440, 1024)));
        Camera = new Camera(Vector3.Zero);
        IsometricView.ResolveInto(Focus, Camera);
        SkyState sky = SkyModel.Evaluate(.5f);
        Render.SetFrameLighting(in sky.Lighting);
        Render.UploadFrameLighting(Camera);
        Views = CampViews(sky.Lighting.SunDirection);

        _inputs = [.. Enumerable.Range(0, players).Select(Facts)];
        Requests = [.. Enumerable.Range(0, players).Select(i => Request(i, Plate))];

        // With the switch off the motion has no clips to wait for, and the players stand in the rest pose.
        Assert.True(SpinWait.SpinUntil(() => Render.ActorMotion.PendingClips == 0, TimeSpan.FromSeconds(30)), "clips still load");
        Render.Figures.Preload();
    }

    internal Render Render { get; }

    internal Camera Camera { get; }

    internal ShadowCasterView[] Views { get; }

    internal FigureRequest[] Requests { get; }

    internal static ActorKey Actor(int i) => new(i == 0 ? ActorKind.LocalPlayer : ActorKind.RemotePlayer, i);

    // The first is the local player: outlined where the world hides it.
    internal static FigureRequest Request(int i, PlayerEquipmentVisuals gear) => new(
        Actor(i), "camp", HumanFigure.PlayerModelPath, gear, ShadowOwnerId: i + 1, Silhouette: i == 0,
        Vector3.Zero, Vector3.Zero);

    // Two rows of four around the focus.
    private static ActorMotionInputs Facts(int i) => new(
        Actor(i), "camp", Focus + new Vector3(((i % 4) * 1.2f) - 1.8f, 0f, ((i / 4) * 1.6f) - .8f), Vector3.UnitZ,
        Vector3.Zero, MoveIntent: false, Grounded: true, IsAlive: true, Discontinuity: false);

    // One frame of motion and the visible pass of every request.
    internal void DrawPlayers()
    {
        Advance();
        Render.Figures.ClearCasters();
        Render.Figures.BeginFrame();
        for (int i = 0; i < Requests.Length; i++)
        {
            Render.DrawFigure(Camera, in Requests[i]);
        }
    }

    internal void Advance() => Render.ActorMotion.Advance(_inputs, Seconds);

    // Runs the frame until every file has arrived, and a few frames more.
    internal void Load(Action frame)
    {
        System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
        frame();
        while (ModelAssets.PendingCount > 0)
        {
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(30), "the files still load");
            ModelAssets.PumpUploads(4);
            Thread.Sleep(1);
            frame();
        }

        for (int i = 0; i < 30; i++)
        {
            ModelAssets.PumpUploads(4);
            frame();
        }
    }

    internal void AssertEveryPlayerIsDrawn()
    {
        for (int i = 0; i < Requests.Length; i++)
        {
            Assert.True(Render.Figures.TryGetAnimation(Requests[i].Actor, out _), $"player {i} is not drawn");
        }

        Assert.Equal(Pieces, Render.Figures.LastDrawCalls);
    }

    // The draws the figures add to one shadow view.
    internal int FigureCasterDraws(int view)
    {
        Bind(Render.ShadowTargets!, view);
        int before = RenderCounters.DrawCalls;
        Render.Figures.DrawCasters(Render.GetShader(Render.ShadowDepthShaderName), in Views[view]);
        return RenderCounters.DrawCalls - before;
    }

    internal static void Bind(ShadowMapTargets targets, int view)
    {
        if (view == 0)
        {
            targets.BeginSun();
        }
        else
        {
            targets.BeginFireTile((view - 1) / FireShadowAtlas.FaceCount, (view - 1) % FireShadowAtlas.FaceCount);
        }
    }

    // The sun's view, then the faces of four fires that stand around the players.
    private static ShadowCasterView[] CampViews(Vector4 sun)
    {
        ShadowCasterView[] views = new ShadowCasterView[1 + (Fires * FireShadowAtlas.FaceCount)];
        ShadowFrame frame = ShadowFrame.ForSun(Focus, sun.Xyz, sun.Y, ShadowSettings.SunResolution, 1f);
        Matrix4 identity = Matrix4.Identity;
        ViewFrustum sunFrustum = ShadowCasterSelection.SunFrustum(in frame.SunLightViewProjection);
        views[0] = new ShadowCasterView(in identity, in frame.SunLightViewProjection, in sunFrustum, Focus);
        Matrix4 projection = FireShadowAtlas.FaceProjection(.1f, 12f);
        for (int fire = 0; fire < Fires; fire++)
        {
            Vector3 flame = Focus + new Vector3(fire < 2 ? -3f : 3f, 1f, fire % 2 == 0 ? -3f : 3f);
            for (int face = 0; face < FireShadowAtlas.FaceCount; face++)
            {
                Matrix4 view = FireShadowAtlas.FaceView(flame, face);
                ViewFrustum frustum = ShadowCasterSelection.FireFaceFrustum(in view, in projection);
                views[1 + (fire * FireShadowAtlas.FaceCount) + face] =
                    new ShadowCasterView(in view, in projection, in frustum, Focus);
            }
        }

        return views;
    }

    public void Dispose() => Render.Dispose();
}
