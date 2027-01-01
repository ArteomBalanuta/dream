using Dream.Rendering.Effects;
using Dream.Rendering.SkillEffects;
using Dream.Rendering.SkillEffects.Looks;
using Dream.Simulation.SkillContracts;
using Dream.Tests.Rendering.SkillEffects.Support;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.SkillEffects;

// Multishot: released at tick 14, over at 40; five bolts over 40 degrees, 14 m in 8 ticks.
public class MultishotLookTests
{
    private const string Key = "skill.multishot";
    private const int Release = 14, Arrival = 22;
    private const float Range = 14f;

    private static readonly Vector3 Eye = new(0f, 0.85f, 0f);
    private static readonly Vector3 Steel = new(0.85f, 0.88f, 0.90f);

    // With the aim along +X the right is +Z.
    private static readonly Vector3 BowHand = new(0.40f, 0.90f, 0.24f);
    private static readonly Vector3 BareHand = new(0.45f, 0.80f, 0f);

    private static LookBench Bench() => new(Key);

    private static (FxInstance[] Core, FxInstance[] All) Write(LookBench bench, float tick, bool bow)
    {
        LookFrame frame = bench.At(tick) with { HoldsBow = bow };
        FxInstance[] quads = new FxInstance[SkillFxDirector.HeldBudget];
        HeldQuads held = new();
        held.Begin(quads, 0);
        MultishotLook.WriteCore(in frame, held);
        int core = held.Count;
        MultishotLook.WriteExtras(in frame, held);
        return (quads[..core], quads[..held.Count]);
    }

    private static Vector3[] Directions(int bolts = 5)
    {
        Vector3[] directions = new Vector3[bolts];
        for (int i = 0; i < bolts; i++)
        {
            float angle = MathHelper.DegreesToRadians(-20f + (40f * i / (bolts - 1)));
            directions[i] = new Vector3(MathF.Cos(angle), 0f, MathF.Sin(angle));
        }

        return directions;
    }

    private static IEnumerable<FxInstance> Trails(IEnumerable<FxInstance> quads) =>
        quads.Where(quad => quad.Stretch >= 0f && quad.Frame == (float)FxFrame.Trail);

    private static IEnumerable<FxInstance> Scores(IEnumerable<FxInstance> quads) =>
        quads.Where(quad => quad.Stretch < 0f);

    private static IEnumerable<FxInstance> Glints(IEnumerable<FxInstance> quads) =>
        quads.Where(quad => quad.Frame == 28f);

    private static void AssertNear(Vector3 expected, Vector3 actual, float tolerance = 0.01f) =>
        Assert.True((expected - actual).Length <= tolerance, $"expected {expected}, got {actual}");

    // Steel at this strength, added to the picture and covering nothing.
    private static uint SteelColour(float strength)
    {
        var colour = SkillColours.Steel * strength;
        return FxInstance.PackColor(colour.X, colour.Y, colour.Z, 0f);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_Heads_Arrive_With_The_Hits(bool bow)
    {
        LookBench bench = Bench();
        float length = bow ? 0.95f : 0.75f;
        float half = bow ? 0.075f : 0.125f;
        Assert.Empty(Write(bench, Release, bow).Core);

        for (int tick = Release + 2; tick <= Arrival; tick++)
        {
            FxInstance[] core = Write(bench, tick, bow).Core;
            Assert.Equal(5, core.Length);
            float flown = Range * (tick - Release) / 8f;
            foreach ((FxInstance head, Vector3 along) in core.Zip(Directions()))
            {
                Assert.Equal(half, head.HalfSize);
                Assert.InRange(head.Frame, (float)FxFrame.Bolt0, (float)FxFrame.Bolt0 + 1f);
                AssertNear(Eye + (along * (flown - (length / 2f))), head.Position);
                Assert.Equal(SteelColour(0.92f), head.Color);
            }
        }

        Assert.Empty(Write(bench, Arrival + 2, bow).Core);
    }

    [Fact]
    public void A_Longer_Flight_Makes_Slower_Heads()
    {
        LookBench bench = Bench();
        bench.Skill = bench.Skill with { FlightTicks = 16 };

        FxInstance middle = Write(bench, Arrival, bow: true).Core[2];

        AssertNear(Eye + (Vector3.UnitX * (7f - 0.475f)), middle.Position);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_Lines_Start_At_The_Hand(bool bow)
    {
        LookBench bench = Bench();
        Vector3 hand = bow ? BowHand : BareHand;

        // One tick after the release the head is 1.75 m out, and the line reaches from the hand to it.
        FxInstance[] lines = Trails(Write(bench, Release + 1, bow).All).ToArray();
        Assert.Equal(5, lines.Length);
        foreach ((FxInstance line, Vector3 along) in lines.Zip(Directions()))
        {
            Assert.Equal(bow ? 0.055f : 0.10f, line.HalfSize);
            AssertNear((hand + Eye + (along * 1.75f)) / 2f, line.Position);
            Assert.Equal(SteelColour(bow ? 0.40f : 0.46f), line.Color);
        }

        // The tail leaves the hand, and the lines are gone when it has come to the end.
        Assert.NotEmpty(Trails(Write(bench, Release + 8, bow).All));
        Assert.Empty(Trails(Write(bench, Release + (bow ? 13 : 11), bow).All));
    }

    [Fact]
    public void Glint_And_Scores_Frame_The_Release()
    {
        LookBench bench = Bench();
        FxInstance early = Assert.Single(Glints(Write(bench, 7, bow: true).All));
        FxInstance late = Assert.Single(Glints(Write(bench, 13, bow: true).All));
        Assert.InRange(early.HalfSize, 0.10f, late.HalfSize);
        Assert.InRange(late.HalfSize, 0.18f, 0.24f);
        AssertNear(BowHand, late.Position);
        Assert.Empty(Glints(Write(bench, Release + 3, bow: true).All));

        FxInstance[] scores = Scores(Write(bench, Release + 1, bow: true).All).ToArray();
        Assert.Equal(5, scores.Length);
        foreach ((FxInstance score, Vector3 along) in scores.Zip(Directions()))
        {
            Assert.Equal(0.85f, score.HalfSize);
            AssertNear(new Vector3(along.X * 1.25f, 0.05f, along.Z * 1.25f), score.Position);
        }

        Assert.Empty(Scores(Write(bench, Release + 6, bow: true).All));
    }

    [Theory]
    [InlineData((int)LookDetail.Half, (int)LookRoom.Enough, 10)]
    [InlineData((int)LookDetail.Core, (int)LookRoom.Enough, 5)]
    [InlineData((int)LookDetail.Full, (int)LookRoom.Least, 5)]
    public void Coarser_Forms_Keep_The_Heads(int detail, int room, int quads)
    {
        LookBench bench = Bench();
        (bench.Detail, bench.Room) = ((LookDetail)detail, (LookRoom)room);

        (FxInstance[] core, FxInstance[] all) = Write(bench, 18, bow: true);

        Assert.Equal(5, core.Length);
        Assert.Equal(quads, all.Length);
    }

    [Fact]
    public void A_Wall_Stops_A_Streak()
    {
        LookBench bench = Bench();
        bench.World.Free = 5f;
        for (int tick = Release + 1; tick <= 40; tick++)
        {
            foreach (FxInstance quad in Write(bench, tick, bow: true).All)
            {
                Assert.True(quad.Position.X <= 5.01f, $"beyond the wall at tick {tick}: {quad.Position}");
            }
        }

        FxInstance[] heads = Write(bench, 20, bow: true).Core;
        AssertNear(Eye + (Vector3.UnitX * (5f - 0.475f)), heads[2].Position);
        Assert.Equal(5, bench.World.LineProbes);

        // Four sparks a streak at the wall, when its head comes there.
        LookBench walled = Bench();
        walled.World.Free = 5f;
        FxParticle[] sparks = walled.Play().Particles.Where(particle => particle.Kind == FxParticleKind.Spark).ToArray();
        Assert.Equal(20, sparks.Length);
        foreach ((FxParticle[] four, Vector3 along) in sparks.Chunk(4).Zip(Directions()))
        {
            Assert.All(four, spark =>
            {
                AssertNear(Eye + (along * 5f), spark.Position);
                Assert.True(Vector3.Dot(spark.Velocity, along) < 0f, "sparks fly back from the wall");
            });
        }

        LookFrame before = walled.At(Release - 1);
        LookFrame after = walled.At(Release + 1);
        for (int cue = 1; cue <= 5; cue++)
        {
            Assert.Equal(float.PositiveInfinity, MultishotLook.CueSeconds(cue, in before));
            Assert.Equal((Release + (8f * 5f / Range)) / 64f, MultishotLook.CueSeconds(cue, in after), 0.0001f);
        }

        Assert.DoesNotContain(Bench().Play().Particles, particle => particle.Kind == FxParticleKind.Spark);
    }

    [Fact]
    public void Without_A_Direction_Nothing_Flies()
    {
        LookBench bench = Bench();
        bench.Direction = Vector3.Zero;
        for (int tick = 0; tick <= 40; tick++)
        {
            Assert.Empty(Write(bench, tick, bow: true).All);
            Assert.False(bench.TryLight(tick, out _));
        }

        FakeStage stage = bench.Play();
        Assert.Empty(stage.Particles);
        Assert.Equal(SkillSound.MultishotCast, Assert.Single(stage.Sounds).Sound);
        Assert.Equal(0, bench.World.LineProbes);
    }

    [Fact]
    public void Sounds_Push_And_Light_Are_Those_Of_The_Design()
    {
        FakeStage stage = Bench().Play();
        Assert.Equal(SkillSound.MultishotCast, Assert.Single(stage.Sounds).Sound);
        Assert.Empty(stage.Kicks);

        // Four puffs at the release, against the direction.
        Assert.Equal(4, stage.Particles.Count);
        Assert.All(stage.Particles, particle =>
        {
            Assert.Equal(FxParticleKind.Ash, particle.Kind);
            Assert.True(particle.Velocity.X < 0f, $"against the aim, not {particle.Velocity}");
        });

        // With a bow the volley, at the release.
        DirectorRig rig = new(new LookTable());
        rig.World.Bows.Add(1);
        rig.World.Bodies[1] = new Vector3(0f, 0.5f, 0f);
        rig.Casts.Add(Key, local: true);
        rig.Draw();
        rig.Run((Release - 1) / 64f);
        Assert.Empty(rig.Stage.Sounds);
        rig.Step();
        Assert.Equal(SkillSound.VolleyCast, Assert.Single(rig.Stage.Sounds).Sound);
        Assert.Empty(rig.Faults);

        // A flash at the release, for 0.2 s.
        LookBench bench = Bench();
        Assert.False(bench.TryLight(Release - 1, out _));
        Assert.True(bench.TryLight(Release, out LookLight light));
        Assert.Equal(3.8f, light.Radius);
        AssertNear(Steel * 0.8f, light.Colour);
        AssertNear(Eye + (Vector3.UnitX * 0.6f), light.Place);
        Assert.True(bench.TryLight(Release + 6.4f, out light));
        AssertNear(Steel * 0.4f, light.Colour);
        Assert.False(bench.TryLight(Release + 13, out _));

        // Without flashes no light and no glint; the heads stay.
        bench.Flashes = 0f;
        Assert.False(bench.TryLight(Release, out _));
        Assert.Empty(Glints(Write(bench, 13, bow: true).All));
        Assert.Equal(5, Write(bench, 18, bow: true).Core.Length);
    }

    [Fact]
    public void It_Keeps_The_Fight_Visible() => LookRules.Check(Bench);
}
