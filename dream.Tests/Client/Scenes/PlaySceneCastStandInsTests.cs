using System.Reflection;
using OpenTK.Mathematics;
using Xunit;
using Dream.Client.Audio;
using Dream.Client.Presentation;
using Dream.Client.Replication;
using Dream.Client.Scenes;
using Dream.Client.Skills;
using Dream.Multiplayer.Sessions;
using Dream.Rendering.Effects;
using Dream.Rendering.SkillEffects;
using Dream.Server;
using Dream.Simulation.Content;
using Dream.Simulation.Runtime;
using Dream.Simulation.World;
using Dream.Tests.Integration;
using Dream.Tests.Server.Persistence.Migrations;

namespace Dream.Tests.Client.Scenes;

// The stand-ins of the running casts in a real PlayScene (no GL) behind a loopback server.
public sealed class PlaySceneCastStandInsTests
{
    private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic;

    [Fact]
    public async Task Only_The_Own_Figure_Swings()
    {
        using MigrationTestDatabase db = new();
        DedicatedServerHost host = ServerBootstrap.CreateAuthoritativeHost(ServerBootstrap.CreatePersistenceBundle(
            db.DatabasePath, MigrationTestDatabase.InitScriptPath, start: new ServerStartOptions(null)));
        await using WireLoopbackServer server = await WireLoopbackServer.StartAsync(host);
        await using HeadlessPlayScene client = await HeadlessPlayScene.JoinAsync(server, "all-stand-ins");
        PlayScene scene = client.Scene;

        T Get<T>(string name) => (T)typeof(PlayScene).GetField(name, Fields)!.GetValue(scene)!;

        ClientCommandTickStream ticks = new(PlayerSessionId.LocalDefault);
        typeof(PlayScene).GetField("_commandTicks", Fields)!.SetValue(scene, ticks);
        scene.AdvanceRunningCasts(0f);
        int own = Get<int>("_serverLocalActorId");
        Assert.NotEqual(0, own);
        CastBook book = Get<CastBook>("_castBook");
        book.Subscribe(scene.Events);
        ServerTickClock clock = Get<ServerTickClock>("_serverTickClock");
        Assert.True(clock.HasEstimate);
        List<SkillCastEvent> events = [];
        using IDisposable listening = scene.Events.Subscribe<SkillCastEvent>(events.Add);

        (int Cuts, int Blows) Counters() => (Get<int>("_localSkillSwingSerial"), Get<int>("_localAttackSerial"));

        // Past the end of the longest of them and the time it stays listed.
        void Run()
        {
            for (int i = 0; i < 130; i++)
            {
                ticks.Advance(1d / 64d, 0, static (_, _, _) => { });
                clock.Advance(1d / 64d);
                scene.AdvanceRunningCasts(1f / 64f);
            }
        }

        (string Key, SkillKind Kind, int Cuts, int Blows, int Events)[] skills =
        [
            ("skill.whirlwind", SkillKind.MeleeSpin, 2, 0, 4),
            ("skill.leap-slam", SkillKind.LeapStrike, 0, 1, 2),
            ("skill.ground-slam", SkillKind.GroundWave, 1, 0, 1),
            ("skill.dash-strike", SkillKind.DashStrike, 1, 0, 1),
            ("skill.multishot", SkillKind.BoltFan, 1, 0, 5),
            ("skill.falling-star", SkillKind.FallingStar, 0, 1, 2),
            ("skill.frost-nova", SkillKind.RingBurst, 1, 0, 3),
            ("skill.war-cry", SkillKind.Shout, 1, 0, 1)
        ];

        foreach (var (key, kind, cuts, blows, sent) in skills)
        {
            (int Cuts, int Blows) before = Counters();
            events.Clear();

            Assert.NotEqual(0, book.StartLocal(key, own, ticks.LastTick + 1, Vector3.Zero, Vector3.UnitX,
                new Vector3(5f, 0f, 0f)));
            Run();

            Assert.Equal((key, before.Cuts + cuts, before.Blows + blows), (key, Counters().Cuts, Counters().Blows));
            Assert.Equal((key, sent), (key, events.Count));

            before = Counters();
            events.Clear();
            ulong start = (ulong)clock.RenderTick + 2;
            scene.Events.Publish(new CastStartReceived(
                new CastEventDelta(own + 100, kind, Vector3.Zero, Vector3.UnitX, 5f, key, start,
                    new Vector3(5f, 0f, 0f)), start, false));
            Run();

            Assert.Equal((key, before.Cuts, before.Blows), (key, Counters().Cuts, Counters().Blows));
            Assert.Equal((key, sent), (key, events.Count));
        }
    }

    [Fact]
    public void Every_Stand_In_Sound_Exists()
    {
        SoundId[] ids = [.. Enum.GetValues<StandInSound>().Select(PlayScene.SoundOf)];

        Assert.Equal(
            [SoundId.Swing, SoundId.Jump, SoundId.BlockBreak, SoundId.Land, SoundId.BlockCrack, SoundId.Respawn], ids);
        Assert.Throws<ArgumentOutOfRangeException>(() => PlayScene.SoundOf((StandInSound)ids.Length));
    }
}
