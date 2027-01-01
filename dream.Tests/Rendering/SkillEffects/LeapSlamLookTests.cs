using Dream.Rendering.Effects;
using Dream.Rendering.SkillEffects;
using Dream.Tests.Rendering.SkillEffects.Support;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.SkillEffects;

// Leap Slam: off at tick 10, held from 16 to 40, down at 50, over at 75; it strikes 2.5 m around the landing.
public class LeapSlamLookTests
{
    private const string Key = "skill.leap-slam";
    private const int Depart = 10, Arrive = 50;

    // 5 m along +X between take-off and landing.
    private static Vector3 Leap(float ticks) =>
        new(5f * Math.Clamp((ticks - Depart) / (Arrive - Depart), 0f, 1f), 0f, 0f);

    private static LookBench Bench() => new(Key) { Path = Leap };

    private static IEnumerable<FxInstance> Cuts(IEnumerable<FxInstance> quads) =>
        quads.Where(quad => quad.Stretch < 0f && quad.Frame == 29f);

    private static IEnumerable<FxInstance> Beads(IEnumerable<FxInstance> quads) =>
        quads.Where(quad => quad.Stretch < 0f && quad.Frame == (float)FxFrame.HaloCore);

    private static IEnumerable<FxInstance> Ribbon(IEnumerable<FxInstance> quads) =>
        quads.Where(quad => quad.Frame == (float)FxFrame.Trail);

    [Theory]
    [InlineData((int)LookDetail.Full, (int)LookRoom.Enough, 2.5f, 12, false)]
    [InlineData((int)LookDetail.Half, (int)LookRoom.Enough, 2.5f, 8, false)]
    [InlineData((int)LookDetail.Core, (int)LookRoom.Enough, 2.5f, 8, true)]
    [InlineData((int)LookDetail.Full, (int)LookRoom.Little, 2.5f, 12, false)]
    [InlineData((int)LookDetail.Full, (int)LookRoom.Least, 2.5f, 8, true)]
    [InlineData((int)LookDetail.Full, (int)LookRoom.Enough, 4f, 12, false)]
    [InlineData((int)LookDetail.Core, (int)LookRoom.Enough, 4f, 8, true)]
    public void The_Ring_Ends_Where_The_Hit_Ends(int detail, int room, float radius, int pieces, bool beads)
    {
        LookBench bench = Bench();
        (bench.Detail, bench.Room) = ((LookDetail)detail, (LookRoom)room);
        bench.Skill = bench.Skill with { Radius = radius };
        Vector3 landing = Leap(Arrive);

        (FxInstance[] before, _) = bench.Write(Arrive - 1);
        Assert.Empty(before);

        // The ring is the core: it opens from 0.7 m and is on the hit radius after 0.13 s.
        foreach ((int tick, float expected) in new[] { (Arrive, 0.7f), (Arrive + 9, radius), (Arrive + 20, radius) })
        {
            (FxInstance[] core, _) = bench.Write(tick);
            FxInstance[] ring = (beads ? Beads(core) : Cuts(core)).ToArray();
            Assert.Equal(pieces, ring.Length);
            Assert.Equal(pieces, core.Length);
            Assert.All(ring, quad =>
            {
                float across = LookRules.Across(landing, beads ? quad.Position : LookRules.Bow(in quad));
                Assert.InRange(across, expected * 0.94f, expected * 1.06f);
                Assert.InRange(quad.Position.Y, 0.03f, 0.08f);
            });
        }

        // Gone 0.42 s after the strike.
        Assert.Empty(bench.Write(Arrive + 28).Core);
    }

    [Fact]
    public void The_Ring_Stays_Where_The_Leap_Came_Down()
    {
        DirectorRig rig = new(new LookTable());
        int serial = rig.Casts.Add(Key, local: true, target: new Vector3(5f, 0f, 0f));
        for (int tick = 0; tick <= Arrive + 7; tick++)
        {
            // The player walks on as soon as the lock ends.
            rig.World.Bodies[1] = (tick > Arrive ? new Vector3(12f, 0f, 3f) : Leap(tick)) + new Vector3(0f, 0.5f, 0f);
            if (tick == 0)
            {
                rig.Draw();
            }
            else
            {
                rig.Step();
            }
        }

        Vector3 landing = Leap(Arrive);
        FxInstance[] drawn = rig.Quads.Take(rig.End).ToArray();
        FxInstance[] ring = Cuts(drawn).ToArray();
        Assert.Equal(12, ring.Length);
        Assert.All(ring, quad => Assert.InRange(LookRules.Across(landing, LookRules.Bow(in quad)), 2.3f, 2.7f));

        FxInstance flash = Assert.Single(drawn, quad => quad.Frame == 28f);
        Assert.InRange(LookRules.Across(landing, flash.Position), 0f, 0.01f);
        Assert.InRange(LookRules.Across(landing, rig.Stage.Lights[^1].Place), 0f, 0.01f);
        Assert.All(
            rig.Stage.Particles.Where(particle => particle.Kind == FxParticleKind.Ring),
            crack => Assert.InRange(LookRules.Across(landing, crack.Position), 0f, 1.5f));
        Assert.Empty(rig.Faults);
        Assert.NotNull(rig.Casts.Of(serial).SkillKey);
    }

    [Fact]
    public void A_Cut_Leap_Keeps_Its_Ribbon()
    {
        // Cut in the air: the body flies on to the landing, and only the ribbon goes with it.
        DirectorRig rig = Cut(endedAt: 30, bodyStopsAt: Arrive, out List<int> ribbon, out List<int> ring);
        Assert.Contains(28, ribbon);
        Assert.Contains(45, ribbon);
        Assert.DoesNotContain(70, ribbon);
        Assert.Empty(ring);
        Assert.Empty(rig.Stage.Kicks);
        Assert.DoesNotContain(rig.Stage.Sounds, sound => sound.Sound == SkillSound.LeapSlamImpact);
        Assert.DoesNotContain(rig.Stage.Particles, particle => particle.Kind == FxParticleKind.Ring);

        // Cut before the take-off: nothing of the leap.
        rig = Cut(endedAt: 8, bodyStopsAt: 8, out ribbon, out ring);
        Assert.Empty(ribbon);
        Assert.Empty(ring);
        Assert.Empty(rig.Stage.Particles);
        Assert.Empty(rig.Stage.Sounds);
    }

    private static DirectorRig Cut(int endedAt, int bodyStopsAt, out List<int> ribbon, out List<int> ring)
    {
        DirectorRig rig = new(new LookTable());
        int serial = rig.Casts.Add(Key, local: true, target: new Vector3(5f, 0f, 0f));
        rig.Casts.End(serial, endedAt / 64f, bodyStopsAt / 64f);
        ribbon = [];
        ring = [];
        for (int tick = 0; tick <= Arrive + 30; tick++)
        {
            rig.World.Bodies[1] = Leap(Math.Min(tick, bodyStopsAt)) + new Vector3(0f, 0.5f, 0f);
            if (tick == 0)
            {
                rig.Draw();
            }
            else
            {
                rig.Step();
            }

            FxInstance[] drawn = rig.Quads.Take(rig.End).ToArray();
            if (Ribbon(drawn).Any())
            {
                ribbon.Add(tick);
            }

            if (Cuts(drawn).Any())
            {
                ring.Add(tick);
            }
        }

        Assert.Empty(rig.Faults);
        return rig;
    }

    [Fact]
    public void Sounds_Push_Light_And_Particles_Are_Those_Of_The_Design()
    {
        LookBench bench = Bench();
        FakeStage stage = bench.Play();

        Assert.Equal(
            [SkillSound.LeapSlamCast, SkillSound.LeapSlamImpact], stage.Sounds.Select(sound => sound.Sound));
        Assert.InRange(LookRules.Across(Leap(Arrive), stage.Sounds[1].Place), 0f, 0.01f);
        (Vector3 direction, float strength, float seconds) = Assert.Single(stage.Kicks);
        Assert.Equal((-Vector3.UnitY, 0.70f, 0.22f), (direction, strength, seconds));

        Assert.Equal(12, stage.Particles.Count(particle => particle.Kind == FxParticleKind.Spark));
        Assert.Equal(28, stage.Particles.Count(particle => particle.Kind == FxParticleKind.Ash));
        Assert.Equal(8, stage.Particles.Count(particle => particle.Kind == FxParticleKind.Ring));

        // The cracks grow with the root of the radius.
        LookBench wide = Bench();
        wide.Skill = wide.Skill with { Radius = 10f };
        float Longest(FakeStage of) =>
            of.Particles.Where(particle => particle.Kind == FxParticleKind.Ring).Max(crack => crack.StartHalfSize);
        Assert.Equal(2f, Longest(wide.Play()) / Longest(stage), 2);

        LookBench other = Bench();
        other.Local = false;
        FakeStage theirs = other.Play();
        Assert.Empty(theirs.Kicks);
        Assert.Equal(2, theirs.Sounds.Count);

        // The sounds on their ticks, and particles at take-off and landing only.
        DirectorRig rig = new(new LookTable());
        rig.Casts.Add(Key, local: true, target: new Vector3(5f, 0f, 0f));
        List<(int Tick, int Sounds, int Particles)> heard = [];
        rig.Draw();
        for (int tick = 1; tick <= 75; tick++)
        {
            int sounds = rig.Stage.Sounds.Count, particles = rig.Stage.Particles.Count;
            rig.World.Bodies[1] = Leap(tick) + new Vector3(0f, 0.5f, 0f);
            rig.Step();
            if (rig.Stage.Sounds.Count > sounds || rig.Stage.Particles.Count > particles)
            {
                heard.Add((tick, rig.Stage.Sounds.Count - sounds, rig.Stage.Particles.Count - particles));
            }
        }

        Assert.Equal([(Depart, 1, 8), (Arrive, 1, 40)], heard);

        // The light of the blow: a flash, for a quarter of a second.
        bench = Bench();
        Assert.False(bench.TryLight(Arrive - 1, out _));
        Assert.True(bench.TryLight(Arrive, out LookLight light));
        Assert.Equal(5.2f, light.Radius);
        Assert.InRange((light.Colour - (new Vector3(0.90f, 0.62f, 0.34f) * 1.6f)).Length, 0f, 0.01f);
        Assert.False(bench.TryLight(Arrive + 17, out _));

        bench.Flashes = 0f;
        Assert.False(bench.TryLight(Arrive + 2, out LookLight dark) && dark.Colour != Vector3.Zero);
        (_, FxInstance[] still) = bench.Write(Arrive + 3);
        Assert.DoesNotContain(still, quad => quad.Frame == 28f);
        Assert.Equal(12, Cuts(still).Count());
    }

    [Fact]
    public void It_Keeps_The_Fight_Visible() => LookRules.Check(Bench);
}
