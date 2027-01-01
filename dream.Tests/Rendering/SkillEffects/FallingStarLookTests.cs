using Dream.Rendering.Effects;
using Dream.Rendering.SkillEffects;
using Dream.Simulation.Content;
using Dream.Simulation.SkillContracts;
using Dream.Tests.Rendering.SkillEffects.Support;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.SkillEffects;

// Falling Star: released at tick 32, strikes at 56, over at 60; 3 m around its target, here 7 m away.
public class FallingStarLookTests
{
    private const string Key = "skill.falling-star";
    private const int Release = 32, Impact = 56;
    private static readonly Vector3 Target = new(7f, 0f, 0f);

    private static LookBench Bench() => new(Key) { Target = Target };

    private static IEnumerable<FxInstance> Flat(IEnumerable<FxInstance> quads, float cell) =>
        quads.Where(quad => quad.Stretch < 0f && quad.Frame == cell);

    private static float OnRing(in FxInstance cut) => LookRules.Across(Target, LookRules.Bow(in cut));

    [Theory]
    [InlineData(3f, 56)]
    [InlineData(4f, 70)]
    public void The_Mark_Closes_At_The_Impact(float radius, int impact)
    {
        LookBench bench = Bench();
        SkillTiming timing = SkillTiming.Create(
            SkillKind.FallingStar,
            [new(SkillMarkKind.Release, Release), new(SkillMarkKind.Impact, impact), new(SkillMarkKind.End, impact + 4)],
            32, 16f);
        bench.Skill = bench.Skill with { Radius = radius, Timing = timing };
        bench.Marks = timing.MarkSeconds.ToArray();

        uint first = 0;
        for (int tick = 0; tick < impact; tick++)
        {
            FxInstance[] core = bench.Write(tick).Core;
            Assert.Equal(14, core.Length);
            Assert.All(core, cut => Assert.Equal((29f, FxInstance.GroundAligned), (cut.Frame, cut.Stretch)));

            // Eight cuts on the hit radius, six that close from it to the middle.
            Assert.All(core[..8], cut => Assert.InRange(OnRing(in cut), radius * 0.94f, radius * 1.06f));
            float closed = MathF.Max(radius * (1f - ((float)tick / impact)), 0.1f);
            Assert.All(core[8..], cut => Assert.InRange(OnRing(in cut), closed * 0.93f, closed * 1.07f));

            // At full strength in its first frame.
            if (tick == 0)
            {
                first = core[0].Color;
                Assert.InRange((int)(byte)first, 60, 130);
            }
            else if (tick <= Release)
            {
                Assert.Equal(first, core[0].Color);
            }
        }

        // At the impact the mark gives way to the ring of the blow, which opens from 1 m to the hit radius.
        foreach ((int tick, float expected) in new[] { (impact, 1f), (impact + 8, radius) })
        {
            FxInstance[] ring = bench.Write(tick).Core;
            Assert.Equal(12, ring.Length);
            Assert.All(ring, cut => Assert.InRange(OnRing(in cut), expected * 0.94f, expected * 1.06f));
        }

        Assert.Empty(bench.Write(impact + 30).All);
    }

    [Theory]
    [InlineData((int)LookDetail.Full, (int)LookRoom.Enough, 8, 6, 0, 0)]
    [InlineData((int)LookDetail.Half, (int)LookRoom.Enough, 8, 0, 1, 0)]
    [InlineData((int)LookDetail.Core, (int)LookRoom.Enough, 0, 0, 2, 0)]
    [InlineData((int)LookDetail.Full, (int)LookRoom.Little, 8, 0, 0, 6)]
    [InlineData((int)LookDetail.Core, (int)LookRoom.Little, 8, 0, 0, 6)]
    [InlineData((int)LookDetail.Full, (int)LookRoom.Least, 0, 0, 0, 14)]
    [InlineData((int)LookDetail.Core, (int)LookRoom.Least, 0, 0, 0, 14)]
    public void The_Mark_Has_A_Cheaper_Form_For_Each_Level_And_Room(
        int detail, int room, int edge, int closing, int rings, int beads)
    {
        LookBench bench = Bench();
        (bench.Detail, bench.Room) = ((LookDetail)detail, (LookRoom)room);
        FxInstance[] core = bench.Write(Release + 8).Core;
        Assert.Equal(edge + closing, Flat(core, 29f).Count());
        Assert.Equal(rings, Flat(core, (float)FxFrame.Ring).Count());
        Assert.Equal(beads, Flat(core, (float)FxFrame.HaloCore).Count());
        Assert.Equal(edge + closing + rings + beads, core.Length);
    }

    [Fact]
    public void Seen_Late_It_Still_Warns()
    {
        DirectorRig rig = new(new LookTable());
        rig.World.Bodies[1] = new Vector3(0f, 0.5f, 0f);
        rig.Casts.Add(Key, local: true, age: 45f / 64f, target: Target);
        rig.Draw();

        FxInstance[] drawn = rig.Quads.Take(rig.End).ToArray();
        Assert.Equal(14, Flat(drawn, 29f).Count());

        // The star is on its way down.
        FxInstance core = Assert.Single(drawn, quad => quad.Frame == (float)FxFrame.HaloCore);
        float u = (45f - Release) / (Impact - Release);
        Assert.Equal(6f * (1f - (u * u)) + 0.25f - 0.07f, core.Position.Y, 2);
        Assert.Empty(rig.Stage.Sounds);
        Assert.Empty(rig.Faults);
    }

    [Fact]
    public void The_Star_Falls_Through_Other_Casts()
    {
        DirectorRig rig = new(new LookTable());
        rig.World.Bodies[1] = new Vector3(0f, 0.5f, 0f);
        rig.Casts.Add(Key, local: true, target: Target);
        rig.Draw();
        rig.Run(40f / 64f);
        rig.Casts.Add("skill.frost-nova", local: true);
        rig.Casts.Add("skill.multishot", local: true);
        rig.Run(6f / 64f);

        FxInstance[] drawn = rig.Quads.Take(rig.End).ToArray();
        Assert.Equal(14, Flat(drawn, 29f).Count(cut => OnRing(in cut) < 3.3f));
        Assert.Contains(drawn, quad => quad.Stretch >= 0f && quad.Position.X == Target.X && quad.Position.Y > 2f);

        rig.Run(12f / 64f);
        Assert.Contains(rig.Stage.Sounds, sound => sound.Sound == SkillSound.FallingStarImpact);
        Assert.Equal(12, Flat(rig.Quads.Take(rig.End), 29f).Count(cut => OnRing(in cut) < 3.3f));
        Assert.Empty(rig.Faults);
    }

    [Theory]
    [InlineData(true, 14f, 1)]
    [InlineData(true, 16f, 0)]
    [InlineData(false, 14f, 0)]
    public void Only_A_Near_Star_Of_Ones_Own_Pushes(bool local, float away, int kicks)
    {
        LookBench bench = Bench();
        bench.Local = local;
        bench.Target = new Vector3(0f, 0f, away);
        FakeStage stage = bench.Play();

        Assert.Equal(kicks, stage.Kicks.Count);
        if (kicks == 1)
        {
            // Away from the impact.
            (Vector3 direction, float strength, float seconds) = stage.Kicks[0];
            Assert.Equal((-Vector3.UnitZ, 0.80f, 0.24f), (direction, strength, seconds));
        }
    }

    [Fact]
    public void Without_A_Target_Nothing_Falls()
    {
        DirectorRig rig = new(new LookTable());
        rig.World.Bodies[1] = new Vector3(0f, 0.5f, 0f);
        rig.Casts.Add(Key, local: true);
        rig.Draw();
        for (int tick = 1; tick <= 70; tick++)
        {
            rig.Step();
            Assert.Equal(0, rig.End);
        }

        Assert.Equal(
            [SkillSound.FallingStarCast, SkillSound.FallingStarImpact], rig.Stage.Sounds.Select(sound => sound.Sound));
        Assert.Empty(rig.Stage.Particles);
        Assert.Empty(rig.Stage.Lights);
        Assert.Empty(rig.Stage.Kicks);
        Assert.Empty(rig.Faults);
    }

    [Fact]
    public void Sounds_Push_And_Light_Are_Those_Of_The_Design()
    {
        FakeStage stage = Bench().Play();
        Assert.Equal(
            [SkillSound.FallingStarCast, SkillSound.FallingStarImpact], stage.Sounds.Select(sound => sound.Sound));
        Assert.InRange(LookRules.Across(Target, stage.Sounds[1].Place), 0f, 0.01f);
        Assert.Equal(16, stage.Particles.Count(particle => particle.Kind == FxParticleKind.Spark));
        Assert.Equal(8, stage.Particles.Count(particle => particle.Kind == FxParticleKind.Ember));
        Assert.Equal(16, stage.Particles.Count(particle => particle.Kind == FxParticleKind.Ash));
        Assert.Equal(8, stage.Particles.Count(particle => particle.Kind == FxParticleKind.Ring));

        DirectorRig rig = new(new LookTable());
        rig.World.Bodies[1] = new Vector3(0f, 0.5f, 0f);
        rig.Casts.Add(Key, local: true, target: Target);
        List<(SkillSound Sound, int Tick)> heard = [];
        rig.Draw();
        for (int tick = 0; tick <= 60; tick++)
        {
            if (tick > 0)
            {
                rig.Step();
            }

            heard.AddRange(rig.Stage.Sounds.Skip(heard.Count).Select(sound => (sound.Sound, tick)));
        }

        Assert.Equal([(SkillSound.FallingStarCast, 0), (SkillSound.FallingStarImpact, Impact)], heard);

        // The light comes down with the star and grows; the blow is a flash on top.
        Vector3 star = new(0.90f, 0.43f, 0.13f);
        LookBench bench = Bench();
        Assert.False(bench.TryLight(Release - 1, out _));
        Assert.True(bench.TryLight(Release, out LookLight light));
        Assert.Equal((5.4f, 6.25f), (light.Radius, light.Place.Y));
        Assert.InRange((light.Colour - (star * 0.3f)).Length, 0f, 0.01f);
        Assert.True(bench.TryLight(Release + 12, out light));
        Assert.Equal(4.75f, light.Place.Y, 2);
        Assert.InRange((light.Colour - (star * 1.15f)).Length, 0f, 0.01f);
        Assert.True(bench.TryLight(Impact, out light));
        Assert.Equal(5.4f, light.Radius);
        Assert.InRange((light.Colour - (star * 2.6f)).Length, 0f, 0.01f);
        Assert.False(bench.TryLight(Impact + 20, out _));

        bench = Bench();
        Assert.Single(bench.Write(Impact + 2).All, quad => quad.Frame == 28f);
        bench.Flashes = 0f;
        Assert.True(bench.TryLight(Release + 12, out _));
        Assert.False(bench.TryLight(Impact + 2, out LookLight dark) && dark.Colour != Vector3.Zero);
        FxInstance[] quads = bench.Write(Impact + 2).All;
        Assert.DoesNotContain(quads, quad => quad.Frame == 28f);
        Assert.Equal(12, Flat(quads, 29f).Count());
    }

    [Fact]
    public void It_Keeps_The_Fight_Visible() => LookRules.Check(
        Bench,
        star: (tick, quad) => tick >= Release && tick < Impact && LookRules.Across(Target, quad.Position) < 0.1f,
        least: tick => tick < Impact ? (14, 4f) : (LookRules.LeastQuads, LookRules.LeastArea));
}
