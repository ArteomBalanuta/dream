using System.Reflection;
using Dream.Application;
using Dream.Client.Presentation;
using Dream.Client.Scenes;
using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Rendering.Core;
using Dream.Rendering.Outfit;
using Dream.Server;
using Dream.Tests.Integration;
using Dream.Tests.Server.Persistence.Migrations;
using Dream.Tests.Support;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.Outfit;

// The scene's own per-frame hand-over to motion. It reads FigureSwitch.UseNew, which is off in the gate, so this
// runs with DREAM_NEW_FIGURE=1 only; its two steps run in every gate in PlaySceneFigureGlTests.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class FigureSceneMotionTests
{
    private const string Session = "figure-motion";
    private const float Frame = 1f / 60f;

    private delegate void AdvanceActorMotion(
        in WorldSessionPresentationState presentation,
        IReadOnlyList<RemotePlayerPresentationState> remotePlayers,
        float seconds);

    public sealed class NewFigureGlFactAttribute : FactAttribute
    {
        public NewFigureGlFactAttribute()
        {
            if (!FigureSwitch.UseNew)
            {
                Skip = "Runs the scene's own method, which hands motion nothing with the old figure; set DREAM_NEW_FIGURE=1.";
            }
            else if (GlFactAttribute.IsDisabled)
            {
                Skip = $"GL test; {GlFactAttribute.EnvironmentVariable}=0 skips tests that need a hidden OpenGL context.";
            }
        }
    }

    [NewFigureGlFact]
    public async Task AdvanceActorMotion_PosesTheLocalPlayer()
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
        typeof(PlayScene).GetField("_render", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(scene, render);
        AdvanceActorMotion advance = typeof(PlayScene)
            .GetMethod(nameof(AdvanceActorMotion), BindingFlags.Instance | BindingFlags.NonPublic)!
            .CreateDelegate<AdvanceActorMotion>(scene);

        RemotePlayerPresentationState[] others =
        [
            .. Enumerable.Range(2, 7).Select(id => new RemotePlayerPresentationState(
                id, $"session-{id}", $"Name {id}",
                new InterpolatedActorPose(new Vector3(3f + (id * .4f), 1.5f, 5f), Vector3.UnitZ), 100, 100,
                IsAlive: true)),
        ];
        ActorKey[] actors =
        [
            new(ActorKind.LocalPlayer, 0),
            .. others.Select(other => new ActorKey(ActorKind.RemotePlayer, other.ActorId)),
        ];

        // The method reads nothing of the presentation.
        void Step() => advance(null!, others, Frame);

        Assert.True(SpinWait.SpinUntil(() => render.ActorMotion.PendingClips == 0, TimeSpan.FromSeconds(30)), "clips still load");
        Step();
        uint[] last = new uint[actors.Length];
        for (int frame = 0; frame < 3; frame++)
        {
            Step();
            for (int i = 0; i < actors.Length; i++)
            {
                Assert.True(render.ActorMotion.TryGet(actors[i], out ActorPose? pose), $"no pose for {actors[i]}");
                Assert.True(pose.Revision > last[i], $"{actors[i]} was not posed in frame {frame}");
                last[i] = pose.Revision;
            }
        }

        for (int i = 0; i < 120; i++)
        {
            Step();
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 60; i++)
        {
            Step();
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}
