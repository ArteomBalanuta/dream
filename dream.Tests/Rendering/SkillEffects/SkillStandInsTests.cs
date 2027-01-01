using Dream.Client.Scenes;
using Dream.Client.Skills;
using Dream.Rendering.Effects;
using Dream.Rendering.SkillEffects;
using Dream.Server;
using Dream.Simulation.Runtime;
using Dream.Tests.Integration;
using Dream.Tests.Rendering.SkillContracts;
using Dream.Tests.Server.Persistence.Migrations;
using OpenTK.Mathematics;
using Xunit;
using System.Reflection;

namespace Dream.Tests.Rendering.SkillEffects;

// Ticks are literals at 64 a second. Dash Strike hits from tick 5 to 21; Leap Slam takes off at 10 and hits at 50.
public class SkillStandInsTests
{
    private const int Caster = 7;
    private const string Dash = "skill.dash-strike";
    private const string Leap = "skill.leap-slam";
    private static readonly Vector3 Feet = new(4f, 1f, -2f);
    private static readonly Vector3 Body = new(6f, 2f, -2f);

    private sealed class World : ISkillFxWorld
    {
        public bool Knows = true;

        public bool TryBody(int actorId, out Vector3 centre)
        {
            centre = Body;
            return Knows && actorId == Caster;
        }

        public bool TryGround(Vector3 near, out float y)
        {
            y = 0f;
            return false;
        }

        public float FreeLength(Vector3 origin, Vector3 direction, float range) => range;

        public bool HoldsBow(int actorId) => false;
    }

    // The game's own effects behind the hub, and everything the stand-ins send, by the tick it came.
    private sealed class Fixture : IDisposable, IStandInSounds
    {
        private static readonly FxViewBasis Basis = new(Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ);
        private static readonly FxFrameInputs Step = new(1f / 64f, new Vector3(10f, 2f, 10f), -Vector3.UnitZ, new Vector3(10f, 2f, 10f), 0f, Basis);

        private readonly SceneEventHub _hub = new();
        private readonly FxSimulation _simulation = new(3u);
        private readonly FxEventBridge _bridge;
        private readonly IDisposable _listening;
        private readonly SkillStandIns _standIns;
        private readonly FxInstance[] _instances = new FxInstance[FxLimits.MaxInstances];
        private int _tick;

        public Fixture()
        {
            _bridge = new FxEventBridge(_hub, _simulation, new FxFlashList());
            _listening = _hub.Subscribe<SkillCastEvent>(evt => Events.Add((_tick, evt)));
            _standIns = new SkillStandIns(_hub, World, this);
        }

        public ScriptedRunningCasts Casts { get; } = new();
        public World World { get; } = new();
        public List<(int Tick, SkillCastEvent Event)> Events { get; } = [];
        public List<(int Tick, StandInSound Sound, Vector3 Place)> Sounds { get; } = [];

        // The tick at which the crescents first lie on the ground, and how many.
        public (int Tick, int Crescents) Struck { get; private set; } = (-1, 0);

        public void Play(StandInSound sound, Vector3 place, float volume, float pitch) => Sounds.Add((_tick, sound, place));

        public void Run(int untilTick)
        {
            while (_tick <= untilTick)
            {
                _standIns.Advance(Casts);
                int count = _simulation.WriteInstances(_instances);
                int crescents = 0;
                for (int i = 0; i < count; i++)
                {
                    crescents += _instances[i].Frame == (float)FxFrame.Arc ? 1 : 0;
                }

                if (Struck.Tick < 0 && crescents > 0)
                {
                    Struck = (_tick, crescents);
                }

                _tick++;
                Casts.Advance(1f / 64f);
                _simulation.Advance(in Step, []);
            }
        }

        public void Dispose()
        {
            _listening.Dispose();
            _bridge.Dispose();
        }
    }

    [Fact]
    public void The_Effect_Strikes_With_The_Hits()
    {
        using Fixture leap = new();
        leap.Casts.Cast(Leap, Caster, 0f, origin: Feet, direction: Vector3.UnitX, target: Feet + new Vector3(5f, 0f, 0f));
        leap.Run(75);

        Assert.Equal((50, 2), leap.Struck);
        Assert.Equal([42, 42], leap.Events.Select(e => e.Tick));
        Assert.Equal([Vector3.UnitX, -Vector3.UnitX], leap.Events.Select(e => e.Event.Direction));
        Assert.All(leap.Events, e => Assert.Equal((SkillFxKind.Arc, Body, 2.5f, Caster),
            (e.Event.Kind, e.Event.Origin, e.Event.Range, e.Event.CasterActorId)));
        Assert.Equal([(10, StandInSound.Jump, Body), (50, StandInSound.BlockBreak, Body)], leap.Sounds);

        using Fixture dash = new();
        dash.Casts.Cast(Dash, Caster, 0f, origin: Feet, direction: Vector3.UnitZ);
        dash.Run(42);

        Assert.Equal((8, 1), dash.Struck);
        var sent = Assert.Single(dash.Events);
        Assert.Equal((0, new SkillCastEvent(SkillFxKind.Arc, Body, Vector3.UnitZ, 5f, Caster)), sent);
        Assert.Equal([(0, StandInSound.Swing, Body)], dash.Sounds);
    }

    [Theory]
    [InlineData(5, 0, 0)]      // before the take-off: nothing at all
    [InlineData(30, 0, 1)]     // in the air: the jump was heard, nothing strikes
    [InlineData(45, 2, 1)]     // after the crescents went out: they play on, no landing sound
    public void A_Cut_Cast_Publishes_Nothing(int endAtTick, int events, int sounds)
    {
        using Fixture leap = new();
        int serial = leap.Casts.Cast(Leap, Caster, 0f, origin: Feet, direction: Vector3.UnitX);
        leap.Casts.End(serial, endAtTick / 64f, 50f / 64f);

        leap.Run(75);

        Assert.Equal((events, sounds), (leap.Events.Count, leap.Sounds.Count));
    }

    [Fact]
    public void A_Cast_Learnt_Late_Plays_Nothing_Of_What_Passed()
    {
        using Fixture leap = new();
        int serial = leap.Casts.Cast(Leap, Caster, 60f / 64f, origin: Feet, direction: Vector3.UnitX);
        leap.Casts.SetAge(serial, 60f / 64f, 60f / 64f);

        leap.Run(20);

        Assert.Empty(leap.Events);
        Assert.Empty(leap.Sounds);
    }

    [Fact]
    public void A_Leap_Onto_Its_Own_Place_Still_Strikes()
    {
        using Fixture leap = new();
        leap.Casts.Cast(Leap, Caster, 0f, origin: Feet, direction: Vector3.Zero, target: Feet);

        leap.Run(60);

        Assert.Equal((50, 2), leap.Struck);
    }

    [Fact]
    public void A_Caster_Without_A_Figure_Is_Shown_Where_The_Cast_Began()
    {
        using Fixture dash = new();
        dash.World.Knows = false;
        dash.Casts.Cast(Dash, Caster, 0f, origin: Feet, direction: Vector3.UnitX);

        dash.Run(1);

        Assert.Equal(Feet + new Vector3(0f, 0.5f, 0f), Assert.Single(dash.Events).Event.Origin);
    }

    [Fact]
    public void A_Skill_Without_A_Row_Is_Not_Shown()
    {
        using Fixture slam = new();
        slam.Casts.Cast("skill.ground-slam", Caster, 0f, origin: Feet, direction: Vector3.UnitX);

        slam.Run(48);

        Assert.Empty(slam.Events);
        Assert.Empty(slam.Sounds);
    }

    [Fact]
    public async Task The_Scene_Shows_Its_Running_Casts()
    {
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
        using MigrationTestDatabase db = new();
        DedicatedServerHost host = ServerBootstrap.CreateAuthoritativeHost(ServerBootstrap.CreatePersistenceBundle(
            db.DatabasePath, MigrationTestDatabase.InitScriptPath, start: new ServerStartOptions(null)));
        await using WireLoopbackServer server = await WireLoopbackServer.StartAsync(host);
        await using HeadlessPlayScene client = await HeadlessPlayScene.JoinAsync(server, "stand-in-effects");
        PlayScene scene = client.Scene;
        List<SkillCastEvent> events = [];
        using IDisposable listening = scene.Events.Subscribe<SkillCastEvent>(events.Add);

        scene.AdvanceRunningCasts(0f);
        int own = (int)typeof(PlayScene).GetField("_serverLocalActorId", fields)!.GetValue(scene)!;
        CastBook book = (CastBook)typeof(PlayScene).GetField("_castBook", fields)!.GetValue(scene)!;
        Assert.NotEqual(0, book.StartLocal(Dash, own, 0, Feet, Vector3.UnitX, null));

        scene.AdvanceRunningCasts(1f / 64f);

        SkillCastEvent sent = Assert.Single(events);
        Assert.Equal((own, client.World.LocalRenderPose.Position), (sent.CasterActorId, sent.Origin));
    }
}
