using Dream.Client.Replication;
using Dream.Client.Scenes;
using Dream.Client.Skills;
using Dream.Rendering.SkillClips;
using Dream.Rendering.SkillContracts;
using Dream.Server;
using Dream.Simulation.Content;
using Dream.Simulation.Runtime;
using Dream.Simulation.World;
using Dream.Tests.Integration;
using Dream.Tests.Rendering.SkillContracts;
using Dream.Tests.Server.Persistence.Migrations;
using OpenTK.Mathematics;
using Xunit;
using System.Reflection;

namespace Dream.Tests.Rendering.SkillClips;

// Ticks are literals at 64 a second. Dash Strike hits from tick 5 to 21, Leap Slam at tick 50. The clips strike
// 11 ticks (cut) and 12 ticks (blow) after their start.
public class CastStandInsTests
{
    private const int Caster = 7;
    private const string Dash = "skill.dash-strike";
    private const string Leap = "skill.leap-slam";

    private sealed class Figure : IOldFigureSwings
    {
        public bool Bow;
        public float Age;
        public readonly List<(int Caster, OldFigureSwing Swing, float Tick)> Swings = [];

        public bool HoldsBow(int casterId) => Bow;

        public void Start(int casterId, OldFigureSwing swing) => Swings.Add((casterId, swing, Age * 64f));
    }

    // Runs one cast at a frame rate from age 0 up to a tick and returns what swung.
    private static Figure Run(string key, bool bow, double framesPerSecond = 64, int untilTick = 90,
        int? endAtTick = null, int? bodyStopsAtTick = null, float startAtTick = 0f)
    {
        ScriptedRunningCasts casts = new();
        CastStandIns standIns = new();
        Figure figure = new() { Bow = bow, Age = startAtTick / 64f };
        int serial = casts.Cast(key, Caster, figure.Age);
        float step = (float)(1d / framesPerSecond);
        while (figure.Age * 64f < untilTick)
        {
            if (endAtTick is { } end && figure.Age * 64f >= end)
            {
                casts.End(serial, end / 64f, bodyStopsAtTick / 64f);
            }

            standIns.Advance(casts, figure);
            casts.Advance(step);
            figure.Age += step;
        }

        return figure;
    }

    [Theory]
    [InlineData(Dash, false, OldFigureSwing.Cut, 2)]
    [InlineData(Dash, true, OldFigureSwing.Cut, 2)]
    [InlineData(Leap, false, OldFigureSwing.Blow, 38)]
    [InlineData(Leap, true, OldFigureSwing.Cut, 39)]
    public void Swings_Start_Where_Their_Strike_Fits(string key, bool bow, OldFigureSwing swing, int tick)
    {
        foreach (double rate in new[] { 30d, 60d, 64d, 144d })
        {
            var started = Assert.Single(Run(key, bow, rate).Swings);

            Assert.Equal((Caster, swing), (started.Caster, started.Swing));
            Assert.InRange(started.Tick, tick - 0.01f, tick + (float)(64d / rate) + 0.01f);
        }
    }

    [Theory]
    [InlineData(Leap, 5, null)]      // before the take-off
    [InlineData(Leap, 20, 50)]       // in the air: the body still comes down
    [InlineData(Dash, 1, null)]
    public void What_Has_Not_Begun_Does_Not_Start(string key, int endAtTick, int? bodyStopsAtTick) =>
        Assert.Empty(Run(key, bow: false, endAtTick: endAtTick, bodyStopsAtTick: bodyStopsAtTick).Swings);

    [Theory]
    [InlineData(38f + 6f, 1)]        // under 0.1 s late
    [InlineData(38f + 13f, 0)]       // 0.2 s late, as after a join
    public void A_Swing_Learnt_Too_Late_Is_Left_Out(float firstSeenTick, int swings) =>
        Assert.Equal(swings, Run(Leap, bow: false, startAtTick: firstSeenTick).Swings.Count);

    [Fact]
    public void A_Skill_Without_A_Row_Never_Swings() =>
        Assert.Empty(Run("skill.ground-slam", bow: false).Swings);

    [Fact]
    public void A_Full_List_Of_Casts_Swings_Once_Each_Without_Allocating()
    {
        SceneEventHub hub = new();
        CastBook book = new();
        book.Subscribe(hub);
        CastStandIns standIns = new();
        CountingFigure figure = new();
        for (int actor = 1; actor <= RunningCast.MaxCasts; actor++)
        {
            hub.Publish(new CastStartReceived(
                new CastEventDelta(actor, SkillKind.DashStrike, Vector3.Zero, Vector3.UnitX, 5f, Dash, 1000), 1000, false));
        }

        // Warm up before the swings fall due at tick 2.
        book.Advance(new CastClocks(0d, 1000d, 1000d, 0));
        standIns.Advance(book, figure);
        Assert.Equal(RunningCast.MaxCasts, book.Count);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int tick = 1; tick <= 30; tick++)
        {
            book.Advance(new CastClocks(0d, 1000d + tick, 1000d + tick, 0));
            standIns.Advance(book, figure);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal(RunningCast.MaxCasts, figure.Count);
    }

    private sealed class CountingFigure : IOldFigureSwings
    {
        public int Count;

        public bool HoldsBow(int casterId) => false;

        public void Start(int casterId, OldFigureSwing swing) => Count++;
    }

    // The own casts raise the counters the local avatar's animation compares; those of others raise nothing.
    [Fact]
    public async Task The_Scene_Counts_The_Swings_Of_Its_Own_Casts_Only()
    {
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
        using MigrationTestDatabase db = new();
        DedicatedServerHost host = ServerBootstrap.CreateAuthoritativeHost(ServerBootstrap.CreatePersistenceBundle(
            db.DatabasePath, MigrationTestDatabase.InitScriptPath, start: new ServerStartOptions(null)));
        await using WireLoopbackServer server = await WireLoopbackServer.StartAsync(host);
        await using HeadlessPlayScene client = await HeadlessPlayScene.JoinAsync(server, "stand-in-swings");
        PlayScene scene = client.Scene;

        T Get<T>(string name) => (T)typeof(PlayScene).GetField(name, fields)!.GetValue(scene)!;

        ClientCommandTickStream ticks = new(Dream.Multiplayer.Sessions.PlayerSessionId.LocalDefault);
        typeof(PlayScene).GetField("_commandTicks", fields)!.SetValue(scene, ticks);
        scene.AdvanceRunningCasts(0f);
        int own = Get<int>("_serverLocalActorId");
        Assert.NotEqual(0, own);
        CastBook book = Get<CastBook>("_castBook");
        book.Subscribe(scene.Events);
        int cuts = Get<int>("_localSkillSwingSerial");
        int blows = Get<int>("_localAttackSerial");
        double render = Get<Dream.Client.Presentation.ServerTickClock>("_serverTickClock").RenderTick;

        void Step(int count)
        {
            for (int i = 0; i < count; i++)
            {
                ticks.Advance(1d / 64d, 0, static (_, _, _) => { });
                scene.AdvanceRunningCasts(1f / 64f);
            }
        }

        scene.Events.Publish(new CastStartReceived(
            new CastEventDelta(own + 100, SkillKind.DashStrike, Vector3.Zero, Vector3.UnitX, 5f, Dash, (ulong)Math.Max(0d, render)),
            (ulong)Math.Max(0d, render), false));
        Step(8);
        Assert.Equal((cuts, blows), (Get<int>("_localSkillSwingSerial"), Get<int>("_localAttackSerial")));

        Assert.NotEqual(0, book.StartLocal(Dash, own, ticks.LastTick + 1, Vector3.Zero, Vector3.UnitX, null));
        Step(8);
        Assert.Equal((cuts + 1, blows), (Get<int>("_localSkillSwingSerial"), Get<int>("_localAttackSerial")));

        Assert.NotEqual(0, book.StartLocal(Leap, own, ticks.LastTick + 1, Vector3.Zero, Vector3.UnitX, null));
        Step(45);
        Assert.Equal((cuts + 1, blows + 1), (Get<int>("_localSkillSwingSerial"), Get<int>("_localAttackSerial")));
    }
}
