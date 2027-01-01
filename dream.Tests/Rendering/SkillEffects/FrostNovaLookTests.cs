using Dream.Rendering.Effects;
using Dream.Rendering.SkillEffects;
using Dream.Tests.Rendering.SkillEffects.Support;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.SkillEffects;

// Frost Nova: bursts at tick 14, at full size at 22, over at 44; 5 m.
public class FrostNovaLookTests
{
    private const string Key = "skill.frost-nova";
    private const int Burst = 14, Full = 22, End = 44;

    private static readonly Vector3 Frost = new(0.50f, 0.70f, 0.90f);

    private static LookBench Bench() => new(Key);

    private static IEnumerable<FxInstance> Cuts(IEnumerable<FxInstance> quads) =>
        quads.Where(quad => quad.Stretch < 0f && quad.Frame == 29f);

    // All that stands is ice.
    private static IEnumerable<FxInstance> Shards(IEnumerable<FxInstance> quads) =>
        quads.Where(quad => quad.Stretch >= 0f);

    private static float FromMiddle(Vector3 place) => LookRules.Across(Vector3.Zero, place);

    [Fact]
    public void The_Ring_Is_The_Hit()
    {
        // The caster walks on after the burst; the ring stays where it began.
        LookBench bench = new(Key) { Path = ticks => new Vector3(MathF.Max(ticks - Burst, 0f) * 0.1f, 0f, 0f) };
        Assert.Empty(bench.Write(Burst - 1).All);
        for (int tick = Burst + 1; tick <= Full + 12; tick++)
        {
            FxInstance[] core = bench.Write(tick).Core;
            float radius = 5f * Math.Min(tick - Burst, 8) / 8f;
            Assert.Equal(12, core.Length);
            Assert.All(core, quad => Assert.InRange(FromMiddle(LookRules.Bow(in quad)), radius - 0.1f, radius + 0.02f));
        }

        Assert.Empty(Cuts(bench.Write(Full + 15).All));

        bench = Bench();
        bench.Skill = bench.Skill with { Radius = 8f };
        Assert.All(bench.Write(Full).Core, quad => Assert.InRange(FromMiddle(LookRules.Bow(in quad)), 7.8f, 8.02f));
        Assert.All(Shards(bench.Write(Full + 1).All),
            quad => Assert.InRange(FromMiddle(quad.Position), 4.7f, 7.8f));
    }

    [Theory]
    [InlineData((int)LookDetail.Half, (int)LookRoom.Enough, 8, 6)]
    [InlineData((int)LookDetail.Full, (int)LookRoom.Little, 12, 12)]
    public void Coarser_Forms_Have_Fewer_Cuts_And_Shards(int detail, int room, int cuts, int shards)
    {
        LookBench bench = Bench();
        (bench.Detail, bench.Room) = ((LookDetail)detail, (LookRoom)room);

        (FxInstance[] core, FxInstance[] all) = bench.Write(Full + 1);

        Assert.Equal(cuts, core.Length);
        Assert.Equal(shards, Shards(all).Count());
    }

    [Theory]
    [InlineData((int)LookDetail.Core, (int)LookRoom.Enough)]
    [InlineData((int)LookDetail.Full, (int)LookRoom.Least)]
    public void The_Smallest_Form_Is_Beads_On_The_Edge(int detail, int room)
    {
        LookBench bench = Bench();
        (bench.Detail, bench.Room) = ((LookDetail)detail, (LookRoom)room);

        FxInstance[] core = bench.Write(Full).Core;

        Assert.Equal(8, core.Length);
        Assert.All(core, quad => Assert.Equal(5f, FromMiddle(quad.Position), 0.01f));
    }

    [Fact]
    public void Ice_Stands_Up_Behind_The_Ring()
    {
        LookBench bench = Bench();
        Assert.Empty(Shards(bench.Write(Burst + 4).All));

        // The inner row first, then the outer one.
        Assert.Equal(6, Shards(bench.Write(Burst + 6).All).Count());
        FxInstance[] shards = Shards(bench.Write(Full + 1).All).ToArray();
        Assert.Equal(12, shards.Length);
        Assert.Equal(6, shards.Count(quad => FromMiddle(quad.Position) is > 2.9f and < 3.5f));
        Assert.Equal(6, shards.Count(quad => FromMiddle(quad.Position) is > 4.4f and < 5.0f));
        Assert.All(shards, quad =>
        {
            Assert.InRange(2f * quad.HalfSize, 0.4f, 0.7f);
            Assert.InRange((quad.Color >> 24) / 255f, 0.01f, 0.63f);
            Assert.True(quad.Position.Y > 0.1f, $"it stands, not {quad.Position}");
        });

        // None is shown longer than 0.65 s, and all are gone at the end.
        int first = Enumerable.Range(0, End).First(tick => Shards(bench.Write(tick).All).Any());
        int after = Enumerable.Range(Full, 60).First(tick => !Shards(bench.Write(tick).All).Any());
        Assert.InRange(after, Full, End);
        Assert.InRange((after - first) / 64f, 0.1f, 0.65f);

        // A place without ground holds no ice; the ring is drawn all the same.
        LookBench bare = Bench();
        bare.World.Ground = _ => null;
        (FxInstance[] core, FxInstance[] all) = bare.Write(Full + 1);
        Assert.Equal(12, core.Length);
        Assert.Empty(Shards(all));
    }

    [Fact]
    public void Sounds_Push_And_Light_Are_Those_Of_The_Design()
    {
        DirectorRig rig = new(new LookTable());
        rig.World.Bodies[1] = new Vector3(0f, 0.5f, 0f);
        rig.Casts.Add(Key, local: true);
        List<(int Tick, SkillSound Sound)> heard = [];
        List<(int Tick, FxParticle Particle)> emitted = [];
        for (int tick = 0; tick <= End; tick++)
        {
            int sounds = rig.Stage.Sounds.Count, particles = rig.Stage.Particles.Count;
            if (tick == 0)
            {
                rig.Draw();
            }
            else
            {
                rig.Step();
            }

            heard.AddRange(rig.Stage.Sounds.Skip(sounds).Select(sound => (tick, sound.Sound)));
            emitted.AddRange(rig.Stage.Particles.Skip(particles).Select(particle => (tick, particle)));
        }

        Assert.Equal([(0, SkillSound.FrostNovaCast), (Burst, SkillSound.FrostNovaImpact)], heard);
        Assert.Empty(rig.Stage.Kicks);
        Assert.Empty(rig.Faults);

        // Pale motes drawn in to the body, gone when it bursts.
        FxParticle[] motes = emitted.Where(e => e.Particle.Kind == FxParticleKind.Ember).Select(e => e.Particle).ToArray();
        Assert.Equal(10, motes.Length);
        Assert.All(motes, mote =>
        {
            Assert.True(Vector2.Dot(mote.Velocity.Xz, mote.Position.Xz) < 0f, "drawn in");
            Assert.InRange(mote.Life, 0.01f, Burst / 64f);
        });

        // Ten sparks outwards at the burst.
        (int Tick, FxParticle Particle)[] sparks = emitted.Where(e => e.Particle.Kind == FxParticleKind.Spark).ToArray();
        Assert.Equal(10, sparks.Length);
        Assert.All(sparks, spark =>
        {
            Assert.Equal(Burst, spark.Tick);
            Assert.True(Vector2.Dot(spark.Particle.Velocity.Xz, spark.Particle.Position.Xz) > 0f, "outwards");
        });

        // The film of frost, once the ring is at full size: what the cells say it is made of.
        (int Tick, FxParticle Particle)[] film = emitted.Where(e => e.Particle.Kind == FxParticleKind.Ring).ToArray();
        Assert.Equal(SkillCells.FilmPieces.Length, film.Length);
        SkillCell cell = SkillCells.Film(0, 0f);
        (int at, FxParticle flat) = film[0];
        Assert.Equal(Full, at);
        Assert.Equal(cell.Frame, flat.Frame);
        Assert.Equal(1.5f, flat.Life);
        Assert.Equal(5f, flat.StartHalfSize, 0.001f);
        Assert.Equal(cell.Colour, flat.Color.Xyz);
        Assert.Equal(cell.Cover - 0.7f, flat.Color.W, 0.001f);

        // A flash at the burst, for 0.35 s.
        LookBench bench = Bench();
        Assert.False(bench.TryLight(Burst - 1, out _));
        Assert.True(bench.TryLight(Burst, out LookLight light));
        Assert.Equal(4.4f, light.Radius);
        Assert.InRange((light.Colour - (Frost * 1.4f)).Length, 0f, 0.01f);
        Assert.InRange(FromMiddle(light.Place), 0f, 0.01f);
        Assert.True(bench.TryLight(Burst + 11.2f, out light));
        Assert.InRange((light.Colour - (Frost * 0.7f)).Length, 0f, 0.01f);
        Assert.False(bench.TryLight(Burst + 23, out _));
        bench.Flashes = 0f;
        Assert.False(bench.TryLight(Burst, out _));
        Assert.Equal(12, bench.Write(Full).Core.Length);
    }

    [Fact]
    public void It_Keeps_The_Fight_Visible() => LookRules.Check(Bench, star: (_, quad) => quad.Stretch >= 0f);
}
