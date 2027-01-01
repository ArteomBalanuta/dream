using System.Reflection;
using Dream.Application;
using Dream.Client.Scenes;
using Dream.Rendering.Actors;
using Dream.Rendering.Animation;
using Dream.Rendering.Contracts;
using Dream.Rendering.Core;
using Dream.Server;
using Dream.Tests.Integration;
using Dream.Tests.Server.Persistence.Migrations;
using Dream.Tests.Support;
using Dream.Tests.Utilities;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Client.Scenes;

// With the old figure no clip, body or item file of the new one is asked for.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class PlaySceneOldFigureTests
{
    [Fact]
    public void TheMotionSystemOfTheGameReadsNoClip()
    {
        // The switch is read once from the environment; with the new figure this holds the other way round.
        ActorMotionSystem motion = new();
        object? clips = typeof(ActorMotionSystem).GetField("_clips", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(motion);

        Assert.Equal(FigureSwitch.UseNew, clips is HumanClipLibrary);
    }

    [GlFact]
    public async Task TheWarmUpAsksForNoActorFile_AndHandsNothingToMotion()
    {
        using MigrationTestDatabase database = new();
        DedicatedServerHost host = ServerBootstrap.CreateAuthoritativeHost(ServerBootstrap.CreatePersistenceBundle(
            database.DatabasePath, MigrationTestDatabase.InitScriptPath, start: new ServerStartOptions(null)));
        await using WireLoopbackServer server = await WireLoopbackServer.StartAsync(host);
        await using HeadlessPlayScene client = await HeadlessPlayScene.JoinAsync(server, "old-figure");

        HiddenGlContext.Run(() =>
        {
            try
            {
                using Render render = new(new GameSettings(new Vector2i(1440, 1024)));
                typeof(PlayScene).GetField("_render", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .SetValue(client.Scene, render);
                int before = ModelAssets.PendingCount;

                client.Scene.PreloadFigure(newFigure: false);

                Assert.Equal(before, ModelAssets.PendingCount);
                Assert.True(client.Scene.CollectActorInputs(false, []).IsEmpty);

                client.Scene.PreloadFigure(newFigure: true);

                Assert.Equal(before + 1, ModelAssets.PendingCount);
            }
            finally
            {
                ModelAssets.DisposeAll();
            }
        });
    }
}
