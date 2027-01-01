using Dream.Client.Scenes;
using Dream.Client.Skills;
using Dream.Rendering.Effects;
using Dream.Rendering.SkillContracts;
using Dream.Rendering.SkillEffects;
using Dream.Server;
using Dream.Simulation.Content;
using Dream.Simulation.Runtime;
using Dream.Simulation.SkillContracts;
using Dream.Tests.Rendering.SkillEffects.Support;
using Dream.Tests.Integration;
using Dream.Tests.Rendering.SkillContracts;
using Dream.Tests.Server.Persistence.Migrations;
using OpenTK.Mathematics;
using Xunit;
using System.Reflection;

namespace Dream.Tests.Rendering.SkillEffects;

// Ticks are literals at 64 a second. Dash Strike hits from tick 5 to 21; Leap Slam takes off at 10 and hits at 50.
// Whirlwind strikes at 10 and 30, Ground Slam at 20, Frost Nova at 14, War Cry at 14; Multishot releases at 14;
// Falling Star is released at 32 and lands at 56.
public class SkillStandInsTests
{
    private const int Caster = 7;
    private const string Dash = "skill.dash-strike";
    private const string Leap = "skill.leap-slam";
    private const string Whirl = "skill.whirlwind";
    private const string Slam = "skill.ground-slam";
    private const string Volley = "skill.multishot";
    private const string Star = "skill.falling-star";
    private const string Nova = "skill.frost-nova";
    private const string Cry = "skill.war-cry";
    private static readonly string[] All = [Whirl, Leap, Slam, Dash, Volley, Star, Nova, Cry];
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

        // Used instead of Casts once it holds one: it takes any key and any marks.
        public HandCasts Hand { get; } = new();
        public List<(float Volume, float Pitch)> Tones { get; } = [];
        public FxInstance[] Instances => _instances;
        public int InstanceCount { get; private set; }
        public World World { get; } = new();
        public List<(int Tick, SkillCastEvent Event)> Events { get; } = [];
        public List<(int Tick, StandInSound Sound, Vector3 Place)> Sounds { get; } = [];

        // The tick at which the crescents first lie on the ground, and how many.
        public (int Tick, int Crescents) Struck { get; private set; } = (-1, 0);

        public void Play(StandInSound sound, Vector3 place, float volume, float pitch)
        {
            Sounds.Add((_tick, sound, place));
            Tones.Add((volume, pitch));
        }

        public void Run(int untilTick)
        {
            while (_tick <= untilTick)
            {
                _standIns.Advance(Hand.Count > 0 ? Hand : Casts);
                int count = _simulation.WriteInstances(_instances);
                InstanceCount = count;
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
                Hand.Advance(1f / 64f);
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
        using Fixture unknown = new();
        unknown.Hand.Add("skill.unknown", Caster, origin: Feet, marks: [10f / 64f, 20f / 64f]);

        unknown.Run(48);

        Assert.Empty(unknown.Events);
        Assert.Empty(unknown.Sounds);
    }

    private static void Near(Vector3 expected, Vector3 actual) =>
        Assert.True((expected - actual).Length < 1e-4f, $"expected {expected}, got {actual}");

    // A cast of one of the eight from Feet towards +X, on a place five metres ahead.
    private static int Cast(Fixture fixture, string key, Vector3? direction = null, bool aimedAtAPlace = true) =>
        fixture.Casts.Cast(key, Caster, 0f, origin: Feet, direction: direction ?? Vector3.UnitX,
            target: aimedAtAPlace ? Feet + new Vector3(5f, 0f, 0f) : null);

    private static SkillDefinition Skill(string key)
    {
        Assert.True(ContentCatalog.Shipped.TryGetSkill(key, out SkillDefinition skill));
        return skill;
    }

    private static Vector3[] Fan()
    {
        Vector3[] directions = new Vector3[SkillShapes.MaxBolts];
        int count = SkillShapes.BoltDirections(Skill(Volley), Vector3.UnitX, directions);
        return directions[..count];
    }

    private static (int Tick, SkillFxKind Kind, Vector3 Origin, Vector3 Direction, float Range, int Caster)[] Expected(
        string key)
    {
        static (int, SkillFxKind, Vector3, Vector3, float, int) Arc(int tick, Vector3 ahead, float range) =>
            (tick, SkillFxKind.Arc, Body, ahead, range, Caster);

        Vector3 onPlace = Feet + new Vector3(5f, 0.9f, 0f);
        float third = MathF.Sqrt(3f) * 0.5f;
        return key switch
        {
            Whirl => [Arc(2, Vector3.UnitX, 3f), Arc(2, -Vector3.UnitX, 3f),
                Arc(22, Vector3.UnitX, 3f), Arc(22, -Vector3.UnitX, 3f)],
            Leap => [Arc(42, Vector3.UnitX, 2.5f), Arc(42, -Vector3.UnitX, 2.5f)],
            Slam => [Arc(12, Vector3.UnitX, 3.5f)],
            Dash => [Arc(0, Vector3.UnitX, 5f)],
            Volley => [.. Fan().Select(along => (14, SkillFxKind.Bolt, Body, along, 14f, Caster))],
            Star => [(48, SkillFxKind.Arc, onPlace, Vector3.UnitX, 3f, 0),
                (48, SkillFxKind.Arc, onPlace, -Vector3.UnitX, 3f, 0)],
            Nova => [Arc(6, Vector3.UnitX, 5f), Arc(6, new Vector3(-0.5f, 0f, third), 5f),
                Arc(6, new Vector3(-0.5f, 0f, -third), 5f)],
            Cry => [(14, SkillFxKind.Mend, Body + new Vector3(0f, 0.4f, 0f), Vector3.Zero, 0f, Caster)],
            _ => []
        };
    }

    [Theory]
    [InlineData(Whirl, 10, 2)]
    [InlineData(Leap, 50, 2)]
    [InlineData(Slam, 20, 1)]
    [InlineData(Dash, 8, 1)]
    [InlineData(Volley, -1, 0)]
    [InlineData(Star, 56, 2)]
    [InlineData(Nova, 14, 3)]
    [InlineData(Cry, -1, 0)]
    public void Every_Skill_Shows_Its_Stand_In(string key, int struckAtTick, int crescents)
    {
        using Fixture fixture = new();
        Cast(fixture, key);

        fixture.Run(90);

        var expected = Expected(key);
        Assert.Equal(expected.Length, fixture.Events.Count);
        for (int i = 0; i < expected.Length; i++)
        {
            var (tick, kind, origin, direction, range, caster) = expected[i];
            (int sentAt, SkillCastEvent sent) = fixture.Events[i];
            Assert.Equal((tick, kind, caster), (sentAt, sent.Kind, sent.CasterActorId));
            Near(origin, sent.Origin);
            Near(direction, sent.Direction);
            Assert.Equal(range, sent.Range, 4);
        }

        Assert.Equal((struckAtTick, crescents), fixture.Struck);
    }

    private static (int Tick, StandInSound Sound, Vector3 Place, float Volume, float Pitch)[] ExpectedSounds(string key)
    {
        Vector3 onPlace = Feet + new Vector3(5f, 0f, 0f);
        return key switch
        {
            Whirl => [(10, StandInSound.Swing, Body, 0.9f, 1f), (30, StandInSound.Swing, Body, 0.9f, 1f)],
            Leap => [(10, StandInSound.Jump, Body, 0.9f, 1f), (50, StandInSound.BlockBreak, Body, 1f, 1f)],
            Slam => [(12, StandInSound.Swing, Body, 0.9f, 1f), (20, StandInSound.BlockBreak, Body, 1f, 1f)],
            Dash => [(0, StandInSound.Swing, Body, 0.9f, 1f)],
            Volley => [(14, StandInSound.Swing, Body, 0.9f, 1.25f)],
            Star => [(32, StandInSound.Land, Body, 1f, 1f), (56, StandInSound.BlockBreak, onPlace, 1f, 1f)],
            Nova => [(14, StandInSound.BlockCrack, Body, 1f, 1.35f)],
            Cry => [(14, StandInSound.Respawn, Body, 1f, 1.3f)],
            _ => []
        };
    }

    // The shipped marks, and the same sixteen ticks later: every moment comes from the marks of the cast.
    [Theory]
    [InlineData(0)]
    [InlineData(16)]
    public void Every_Skill_Sounds_With_Its_Marks(int laterTicks)
    {
        foreach (string key in All)
        {
            using Fixture fixture = new();
            float[] marks = [.. SkillTiming.Of(key).MarkSeconds.ToArray().Select(s => s + (laterTicks / 64f))];
            fixture.Hand.Add(key, Caster, origin: Feet, direction: Vector3.UnitX,
                target: Feet + new Vector3(5f, 0f, 0f), marks: marks);

            fixture.Run(110);

            var expected = ExpectedSounds(key);
            // The dash's sound goes out with its crescent, which is never before the cast began.
            int[] ticks = key == Dash && laterTicks > 0 ? [13] : [.. expected.Select(e => e.Tick + laterTicks)];
            Assert.Equal(ticks, fixture.Sounds.Select(s => s.Tick));
            Assert.Equal(expected.Select(e => (e.Sound, e.Place)), fixture.Sounds.Select(s => (s.Sound, s.Place)));
            Assert.Equal(expected.Select(e => (e.Volume, e.Pitch)), fixture.Tones);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_Ring_Of_War_Cry_Lies_On_The_Ground(bool ownBody)
    {
        using Fixture fixture = new();
        fixture.World.Knows = ownBody;
        Cast(fixture, Cry);

        fixture.Run(15);

        FxInstance ring = Assert.Single(
            fixture.Instances.Take(fixture.InstanceCount), quad => quad.Frame == (float)FxFrame.Ring);
        float feet = ownBody ? Body.Y - 0.5f : Feet.Y;
        Assert.InRange(ring.Position.Y, feet, feet + 0.1f);
    }

    [Theory]
    [InlineData(Whirl, 1, 0, 0)]
    [InlineData(Whirl, 15, 2, 1)]    // between the two turns
    [InlineData(Whirl, 25, 4, 1)]    // the second crescents play on, no second sound
    [InlineData(Slam, 5, 0, 0)]
    [InlineData(Slam, 15, 1, 1)]
    [InlineData(Slam, 40, 1, 2)]
    [InlineData(Volley, 10, 0, 0)]
    [InlineData(Volley, 20, 5, 1)]
    [InlineData(Star, 20, 0, 0)]
    [InlineData(Star, 40, 0, 1)]
    [InlineData(Star, 50, 2, 1)]
    [InlineData(Nova, 3, 0, 0)]
    [InlineData(Nova, 10, 3, 0)]
    [InlineData(Cry, 10, 0, 0)]
    public void A_Cut_Skill_Sends_Nothing_More(string key, int endAtTick, int events, int sounds)
    {
        using Fixture fixture = new();
        int serial = Cast(fixture, key);
        fixture.Casts.End(serial, endAtTick / 64f);

        fixture.Run(90);

        Assert.Equal((events, sounds), (fixture.Events.Count, fixture.Sounds.Count));
    }

    [Fact]
    public void What_Is_Missing_Is_Left_Out()
    {
        // Learnt late: nothing of what has passed.
        foreach (string key in All)
        {
            using Fixture late = new();
            int serial = Cast(late, key);
            late.Casts.SetAge(serial, 70f / 64f, 70f / 64f);
            late.Run(5);

            Assert.Empty(late.Events);
            Assert.Empty(late.Sounds);
        }

        // No body: where the cast began.
        foreach (string key in All)
        {
            using Fixture unseen = new();
            unseen.World.Knows = false;
            Cast(unseen, key);
            unseen.Run(90);

            Vector3 origin = key switch
            {
                Star => Feet + new Vector3(5f, 0.9f, 0f),
                Cry => Feet + new Vector3(0f, 0.9f, 0f),
                _ => Feet + new Vector3(0f, 0.5f, 0f)
            };
            Assert.NotEmpty(unseen.Events);
            Assert.All(unseen.Events, e => Near(origin, e.Event.Origin));
        }

        // No target: no crescents for the star, which is still heard.
        using (Fixture star = new())
        {
            Cast(star, Star, aimedAtAPlace: false);
            star.Run(90);

            Assert.Empty(star.Events);
            Assert.Equal([(32, StandInSound.Land, Body), (56, StandInSound.BlockBreak, Body)], star.Sounds);
        }

        // No direction: nothing where nothing would strike, and all around ahead is +Z.
        foreach ((string key, int events) in new[] { (Volley, 0), (Slam, 0), (Whirl, 4), (Leap, 2), (Nova, 3) })
        {
            using Fixture unaimed = new();
            Cast(unaimed, key, direction: Vector3.Zero);
            unaimed.Run(90);

            Assert.Equal(events, unaimed.Events.Count);
            Assert.NotEmpty(unaimed.Sounds);
            if (events > 0)
            {
                Near(Vector3.UnitZ, unaimed.Events[0].Event.Direction);
            }
        }
    }

    private sealed class CountingSounds : IStandInSounds
    {
        public int Count;

        public void Play(StandInSound sound, Vector3 place, float volume, float pitch) => Count++;
    }

    // A published event may allocate its record, so only the frames without one are measured.
    [Fact]
    public void A_Full_List_Of_Casts_Is_Shown_Without_Allocating_Between_Events()
    {
        SceneEventHub hub = new();
        int events = 0;
        using IDisposable listening = hub.Subscribe<SkillCastEvent>(_ => events++);
        CountingSounds sounds = new();
        SkillStandIns standIns = new(hub, new World(), sounds);
        HandCasts casts = new();

        void Fill()
        {
            casts.Clear();
            for (int i = 0; i < RunningCast.MaxCasts; i++)
            {
                casts.Add(All[i % All.Length], actor: i + 1, target: Feet);
            }
        }

        // Warm up through every moment once.
        Fill();
        for (int tick = 0; tick <= 90; tick++)
        {
            standIns.Advance(casts);
            casts.Advance(1f / 64f);
        }

        Fill();
        (int warmEvents, int warmSounds) = (events, sounds.Count);
        int measured = 0;
        long allocated = 0;
        for (int tick = 0; tick <= 90; tick++)
        {
            int published = events;
            long before = GC.GetAllocatedBytesForCurrentThread();
            standIns.Advance(casts);
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            if (events == published)
            {
                measured++;
                allocated += bytes;
            }

            casts.Advance(1f / 64f);
        }

        Assert.Equal(0, allocated);
        Assert.InRange(measured, 45, 90);
        Assert.True(events > warmEvents && sounds.Count > warmSounds);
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
