using System.Reflection;
using Dream.Client.Presentation;
using Dream.Client.Scenes;
using Dream.Multiplayer.Protocol;
using Dream.Server;
using Dream.Tests.Integration;
using Dream.Tests.Server.Persistence.Migrations;
using Dream.Tests.Utilities;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Client.Scenes;

// What the local player's cast results do to the cleave swing, and the motion hooks on a scene that
// has no Render.
public sealed class PlaySceneMotionSkillTests
{
    private const string Session = "motion-skills";

    private delegate void AdvanceHook(
        in WorldSessionPresentationState presentation,
        IReadOnlyList<RemotePlayerPresentationState> remotePlayers,
        float seconds);

    [Fact]
    public async Task OnlyAnAcceptedCleaveOfTheLocalPlayer_RaisesTheSwingCounter()
    {
        using MigrationTestDatabase db = new();
        await using WireLoopbackServer server = await StartAsync(db);
        await using HeadlessPlayScene client = await HeadlessPlayScene.JoinAsync(server, Session);
        int before = Swings(client);

        client.Scene.ApplyReplicatedMessage(Cast(client.SessionId, 1, "skill.bolt"));
        client.Scene.ApplyReplicatedMessage(Cast(client.SessionId, 2, "skill.mend"));
        client.Scene.ApplyReplicatedMessage(Cast(client.SessionId, 3, "skill.unheard-of"));
        client.Scene.ApplyReplicatedMessage(Cast("somebody-else", 4, "skill.cleave"));
        client.Scene.ApplyReplicatedMessage(new ServerActionMessage(new AuthoritativeActionResult(client.SessionId, 5, 1, false, null)));
        Assert.Equal(before, Swings(client));

        client.Scene.ApplyReplicatedMessage(Cast(client.SessionId, 6, "skill.cleave"));
        Assert.Equal(before + 1, Swings(client));
    }

    [Fact]
    public async Task BothHooks_RunOnASceneWithoutRender_AndAllocateNothing()
    {
        using MigrationTestDatabase db = new();
        await using WireLoopbackServer server = await StartAsync(db);
        await using HeadlessPlayScene client = await HeadlessPlayScene.JoinAsync(server, Session);
        AdvanceHook advance = typeof(PlayScene)
            .GetMethod("AdvanceActorMotion", BindingFlags.Instance | BindingFlags.NonPublic)!
            .CreateDelegate<AdvanceHook>(client.Scene);
        WorldSessionPresentationState presentation = null!;
        RemotePlayerPresentationState[] remotePlayers = [];

        long bytes = AllocationAssert.AtMost(0, () =>
        {
            advance(in presentation, remotePlayers, 1f / 60f);
            client.Scene.OnLocalSkill("skill.bolt", Vector3.UnitX);
        });

        Assert.Equal(0L, bytes);
    }

    private static ServerActionMessage Cast(string sessionId, ulong sequence, string key) =>
        new(new AuthoritativeActionResult(sessionId, sequence, 1, true, new AbilityUsedResult(key, 0, 0, 0)));

    private static int Swings(HeadlessPlayScene client) =>
        (int)typeof(PlayScene)
            .GetField("_localSkillSwingSerial", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(client.Scene)!;

    private static async Task<WireLoopbackServer> StartAsync(MigrationTestDatabase db)
    {
        DedicatedServerHost host = ServerBootstrap.CreateAuthoritativeHost(
            ServerBootstrap.CreatePersistenceBundle(db.DatabasePath, MigrationTestDatabase.InitScriptPath, start: new ServerStartOptions(null)));
        return await WireLoopbackServer.StartAsync(host);
    }
}
