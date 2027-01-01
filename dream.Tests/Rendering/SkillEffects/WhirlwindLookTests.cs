using Dream.Rendering.Effects;
using Dream.Rendering.SkillEffects;
using Dream.Tests.Rendering.SkillEffects.Support;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.SkillEffects;

// Whirlwind: strikes 3 m around the caster at ticks 10 and 30, second turn over at 52, ends at 72. The blade turns
// to the caster's left, once from one strike to the next.
public class WhirlwindLookTests
{
    private const string Key = "skill.whirlwind";
    private const int First = 10, Second = 30, Spun = 52;

    // Walks along +Z while it spins.
    private static Vector3 Walk(float ticks) => new(0f, 0f, ticks / 32f);

    private static LookBench Bench() => new(Key) { Path = Walk };

    private static IEnumerable<FxInstance> Cuts(IEnumerable<FxInstance> quads) =>
        quads.Where(quad => quad.Stretch < 0f && quad.Frame == 29f);

    private static IEnumerable<FxInstance> Beads(IEnumerable<FxInstance> quads) =>
        quads.Where(quad => quad.Stretch < 0f && quad.Frame == (float)FxFrame.HaloCore);

    private static byte Red(in FxInstance quad) => (byte)quad.Color;

    // The way from the feet at this tick to the brightest piece of the circle.
    private static Vector2 Brightest(LookBench bench, int tick, Vector3 feet)
    {
        (FxInstance[] core, _) = bench.Write(tick);
        FxInstance quad = core.MaxBy(piece => Red(in piece));
        Vector3 place = quad.Frame == 29f ? LookRules.Bow(in quad) : quad.Position;
        return new Vector2(place.X - feet.X, place.Z - feet.Z).Normalized();
    }

    private static void AssertTowards(Vector2 expected, Vector2 actual) =>
        Assert.True((expected - actual).Length < 0.15f, $"towards {expected}, not {actual}");

    [Theory]
    [InlineData((int)LookDetail.Full, (int)LookRoom.Enough, 3f, 12, false)]
    [InlineData((int)LookDetail.Half, (int)LookRoom.Enough, 3f, 8, false)]
    [InlineData((int)LookDetail.Core, (int)LookRoom.Enough, 3f, 8, true)]
    [InlineData((int)LookDetail.Full, (int)LookRoom.Little, 3f, 12, false)]
    [InlineData((int)LookDetail.Full, (int)LookRoom.Least, 3f, 8, true)]
    [InlineData((int)LookDetail.Full, (int)LookRoom.Enough, 4.5f, 12, false)]
    [InlineData((int)LookDetail.Core, (int)LookRoom.Enough, 4.5f, 8, true)]
    public void The_Blade_Passes_The_Aim_At_Both_Strikes(int detail, int room, float radius, int pieces, bool beads)
    {
        LookBench bench = Bench();
        (bench.Detail, bench.Room) = ((LookDetail)detail, (LookRoom)room);
        bench.Skill = bench.Skill with { Radius = radius };

        Assert.Empty(bench.Write(First - 5).All);

        // The circle lies on the hit radius around the feet of the body as it is now.
        foreach (int tick in new[] { First, Second, Spun - 5 })
        {
            (FxInstance[] core, _) = bench.Write(tick);
            FxInstance[] circle = (beads ? Beads(core) : Cuts(core)).ToArray();
            Assert.Equal(pieces, circle.Length);
            Assert.Equal(pieces, core.Length);
            Assert.All(circle, quad =>
            {
                float across = LookRules.Across(Walk(tick), beads ? quad.Position : LookRules.Bow(in quad));
                Assert.InRange(across, radius * 0.94f, radius * 1.06f);
                Assert.InRange(quad.Position.Y, 0.03f, 0.08f);
            });
        }

        // On the aim (+X) at both strikes, and to its left (-Z) a quarter of a turn later.
        AssertTowards(Vector2.UnitX, Brightest(bench, First, Walk(First)));
        AssertTowards(Vector2.UnitX, Brightest(bench, Second, Walk(Second)));
        AssertTowards(-Vector2.UnitY, Brightest(bench, First + 5, Walk(First + 5)));

        // Gone 0.06 s after the second turn.
        Assert.Empty(bench.Write(Spun + 5).All);
    }

    [Fact]
    public void Other_Marks_Move_The_Turns()
    {
        LookBench bench = Bench();
        bench.Marks = [20f / 64f, 52f / 64f, 90f / 64f, 100f / 64f];

        Assert.Empty(bench.Write(12).All);
        AssertTowards(Vector2.UnitX, Brightest(bench, 20, Walk(20)));
        AssertTowards(Vector2.UnitX, Brightest(bench, 52, Walk(52)));
        AssertTowards(-Vector2.UnitY, Brightest(bench, 28, Walk(28)));
        Assert.NotEmpty(bench.Write(80).Core);
    }

    [Fact]
    public void The_Blade_And_Its_Trail_Go_With_The_Body()
    {
        LookBench bench = Bench();
        (FxInstance[] core, FxInstance[] all) = bench.Write(20);
        FxInstance[] extras = all.Skip(core.Length).ToArray();

        FxInstance[] wind = Cuts(extras).ToArray();
        Assert.Equal(4, wind.Length);
        float[] radii = wind.Select(quad => LookRules.Across(Walk(20), LookRules.Bow(in quad))).ToArray();
        float[] expected = [1.40f, 1.69f, 1.99f, 2.29f];
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.InRange(radii[i], expected[i] - 0.05f, expected[i] + 0.05f);
        }

        FxInstance[] trail = extras.Where(quad => quad.Frame == (float)FxFrame.Trail).ToArray();
        Assert.Equal(8, trail.Length);
        Assert.All(trail, quad =>
        {
            Assert.InRange(LookRules.Across(Walk(20), quad.Position), 1.0f, 1.2f);
            Assert.InRange(quad.Position.Y, 0.58f, 0.94f);
        });

        // Half: fewer pieces behind the blade. Core: none.
        bench.Detail = LookDetail.Half;
        (core, all) = bench.Write(20);
        Assert.Equal(4, all.Length - core.Length);
        bench.Detail = LookDetail.Core;
        (core, all) = bench.Write(20);
        Assert.Equal(core.Length, all.Length);
    }

    [Fact]
    public void Without_A_Direction_It_Still_Turns()
    {
        LookBench bench = new(Key) { Direction = Vector3.Zero };

        // It takes +Z, whose left is +X.
        AssertTowards(Vector2.UnitY, Brightest(bench, First, Vector3.Zero));
        AssertTowards(Vector2.UnitX, Brightest(bench, First + 5, Vector3.Zero));
        AssertTowards(Vector2.UnitY, Brightest(bench, Second, Vector3.Zero));

        FakeStage stage = bench.Play();
        Assert.Equal(20, stage.Particles.Count(particle => particle.Kind == FxParticleKind.Ash));
        Assert.Equal(16, stage.Particles.Count(particle => particle.Kind == FxParticleKind.Spark));
    }

    [Fact]
    public void Without_A_Body_It_Is_Only_Heard()
    {
        LookBench bench = new(Key) { HasBody = false };

        Assert.Empty(bench.Write(First).All);
        Assert.False(bench.TryLight(First, out _));
        FakeStage stage = bench.Play();
        Assert.Empty(stage.Particles);
        Assert.Single(stage.Sounds);
    }

    [Fact]
    public void Sounds_Push_And_Light_Are_Those_Of_The_Design()
    {
        FakeStage stage = new LookBench(Key).Play();
        Assert.Equal(SkillSound.WhirlwindCast, Assert.Single(stage.Sounds).Sound);
        Assert.Empty(stage.Kicks);
        Assert.Equal(20, stage.Particles.Count(particle => particle.Kind == FxParticleKind.Ash));
        Assert.Equal(16, stage.Particles.Count(particle => particle.Kind == FxParticleKind.Spark));

        // Heard from the start; 4 puffs then, and 8 sparks on the edge at each strike.
        DirectorRig rig = new(new LookTable());
        rig.Casts.Add(Key, local: true);
        rig.World.Bodies[1] = new Vector3(0f, 0.5f, 0f);
        List<(int Tick, int Sounds)> heard = [];
        List<int> sparks = [];
        for (int tick = 0; tick <= 72; tick++)
        {
            int sounds = rig.Stage.Sounds.Count, before = rig.Stage.Particles.Count;
            if (tick == 0)
            {
                rig.Draw();
                Assert.Equal(4, rig.Stage.Particles.Count);
            }
            else
            {
                rig.Step();
            }

            if (rig.Stage.Sounds.Count > sounds)
            {
                heard.Add((tick, rig.Stage.Sounds.Count - sounds));
            }

            sparks.AddRange(rig.Stage.Particles.Skip(before)
                .Where(particle => particle.Kind == FxParticleKind.Spark).Select(_ => tick));
        }

        Assert.Equal([(0, 1)], heard);
        Assert.Equal(8, sparks.Count(tick => tick >= First && tick <= First + 3));
        Assert.Equal(8, sparks.Count(tick => tick >= Second && tick <= Second + 3));
        Assert.Empty(rig.Faults);

        // A steady light that rises to the first strike and fades after the second; no flash.
        LookBench bench = new(Key) { Flashes = 0f };
        Vector3 peak = new Vector3(0.85f, 0.88f, 0.90f) * 0.5f;
        Assert.True(bench.TryLight(First / 2, out LookLight light));
        Assert.Equal(3.4f, light.Radius);
        Assert.InRange((light.Colour - (peak * 0.5f)).Length, 0f, 0.01f);
        foreach (int tick in new[] { First, Second })
        {
            Assert.True(bench.TryLight(tick, out light));
            Assert.InRange((light.Colour - peak).Length, 0f, 0.01f);
        }

        Assert.False(bench.TryLight(Spun + 1, out _));
    }

    [Fact]
    public void It_Keeps_The_Fight_Visible() => LookRules.Check(Bench);
}
