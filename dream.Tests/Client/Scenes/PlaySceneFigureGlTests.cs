using System.Reflection;
using Dream.Application;
using Dream.Client.Presentation;
using Dream.Client.Scenes;
using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Rendering.Core;
using Dream.Server;
using Dream.Simulation.Players;
using Dream.Tests.Integration;
using Dream.Tests.Server.Persistence.Migrations;
using Dream.Tests.Support;
using Dream.Tests.Utilities;
using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Client.Scenes;

// The new figure from the scene's facts to its draw: a real scene, a real Render in a hidden context, the local
// player and seven remote ones, handed over by the renderers the scene uses.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class PlaySceneFigureGlTests
{
    private const string Session = "figure-scene";
    private const float Frame = 1f / 120f;
    private static readonly PlayerEquipmentVisuals Gear =
        new(MainHand: "held.weapon.sword", Body: "worn.body.plate-cuirass");

    [GlFact]
    public async Task LocalAndRemotePlayersAreAdvancedAndDrawn_AndAWarmFrameAllocatesNothing()
    {
        using MigrationTestDatabase database = new();
        DedicatedServerHost host = ServerBootstrap.CreateAuthoritativeHost(ServerBootstrap.CreatePersistenceBundle(
            database.DatabasePath, MigrationTestDatabase.InitScriptPath, start: new ServerStartOptions(null)));
        await using WireLoopbackServer server = await WireLoopbackServer.StartAsync(host);
        await using HeadlessPlayScene client = await HeadlessPlayScene.JoinAsync(server, Session);

        HiddenGlContext.Run(() =>
        {
            try
            {
                Play(client.Scene);
            }
            finally
            {
                ModelAssets.DisposeAll();
            }
        });
    }

    private static void Play(PlayScene scene)
    {
        using Render render = new(new GameSettings(new Vector2i(1440, 1024)));
        Set(scene, "_render", render);
        Set(scene, "_localEquipmentVisuals", Gear);
        LocalPlayerRenderer local = new(render, newFigure: true, render.DrawFigure);
        RemotePlayerRenderer remotes = new(render, newFigure: true, render.DrawFigure, render.ForgetFigure);

        Camera camera = new(Vector3.Zero);
        IsometricView.ResolveInto(new Vector3(5f, 1.5f, 5f), camera);
        RemotePlayerPresentationState[] others =
        [
            .. Enumerable.Range(2, 7).Select(id => new RemotePlayerPresentationState(
                id, $"session-{id}", $"Name {id}",
                new InterpolatedActorPose(new Vector3(3f + (id * .4f), 1.5f, 5f), Vector3.UnitZ), 100, 100,
                IsAlive: true, Equipment: Gear)),
        ];
        LocalPlayerPresentationState own = new(new Vector3(5f, 1.5f, 5f), Vector3.UnitZ, false);
        ActorKey[] actors =
        [
            new(ActorKind.LocalPlayer, 0),
            .. others.Select(other => new ActorKey(ActorKind.RemotePlayer, other.ActorId)),
        ];

        int Step()
        {
            ReadOnlySpan<ActorMotionInputs> inputs = scene.CollectActorInputs(true, others);
            render.ActorMotion.Advance(inputs, Frame);
            render.Figures.BeginFrame();
            local.Draw(own, camera, Frame);
            return remotes.Draw(camera, others, Frame).ModelCount;
        }

        render.Figures.Preload();
        Step();
        Assert.All(actors, actor => Assert.True(render.ActorMotion.TryGet(actor, out _), actor.ToString()));
        uint[] before = [.. actors.Select(actor => Revision(render, actor))];
        Step();
        Assert.All(actors.Zip(before), pair => Assert.True(Revision(render, pair.First) > pair.Second));

        // Until the body and both items are there, then a second of warm-up.
        for (int i = 0; ModelAssets.PendingCount > 0; i++)
        {
            Assert.True(i < 10_000, "the actor files still load");
            ModelAssets.PumpUploads(4);
            Thread.Sleep(1);
            Step();
        }

        for (int i = 0; i < 120; i++)
        {
            Step();
        }

        Assert.Equal(others.Length, Step());
        Assert.All(actors, actor => Assert.True(render.Figures.TryGetAnimation(actor, out _), actor.ToString()));
        Assert.Equal(3, render.Figures.LastDrawCalls);

        long allocated = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 60; i++)
        {
            Step();
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - allocated);
        Assert.Equal(ErrorCode.NoError, GL.GetError());
    }

    private static uint Revision(Render render, ActorKey actor)
    {
        Assert.True(render.ActorMotion.TryGet(actor, out ActorPose? pose));
        return pose.Revision;
    }

    private static void Set(PlayScene scene, string field, object value) =>
        typeof(PlayScene).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(scene, value);
}
