using Dream.Rendering.Effects;
using Dream.Rendering.SkillEffects;
using Dream.Simulation.Content;
using Dream.Simulation.SkillContracts;
using Dream.Tests.Rendering.SkillEffects.Support;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.SkillEffects;

// Ground Slam: strikes at tick 20, its wave ends at 44, over at 48; 8 m far and 2.4 m wide, along +X here.
public class GroundSlamLookTests
{
    private const string Key = "skill.ground-slam";
    private const int Strike = 20, WaveEnd = 44;

    private static LookBench Bench() => new(Key);

    private static LookBench Longer()
    {
        LookBench bench = Bench();
        SkillTiming timing = SkillTiming.Create(
            SkillKind.GroundWave,
            [new(SkillMarkKind.Strike, 10), new(SkillMarkKind.WaveEnd, 50), new(SkillMarkKind.End, 60)], 20, 12f);
        bench.Skill = bench.Skill with { Range = 12f, Width = 3f, Timing = timing };
        bench.Marks = timing.MarkSeconds.ToArray();
        return bench;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_Edge_Runs_With_The_Wave(bool changed)
    {
        (int first, int last) = changed ? (10, 50) : (Strike, WaveEnd);
        LookBench Made() => changed ? Longer() : Bench();
        LookBench cuts = Made();
        LookBench beads = Made();
        beads.Room = LookRoom.Least;

        Assert.Empty(cuts.Write(first - 1).All);
        for (int tick = first; tick <= last; tick++)
        {
            float front = SkillShapes.WaveFront(cuts.Skill, tick);
            FxInstance edge = cuts.Write(tick).Core[0];
            Assert.Equal((29f, FxInstance.GroundAligned), (edge.Frame, edge.Stretch));
            Assert.Equal(front, LookRules.Bow(in edge).X, 2);

            // From side to side of the lane, the bow forwards.
            Assert.Equal(cuts.Skill.Width, LookRules.Across(
                LookRules.Point(in edge, -0.75f, -0.5f / 32f), LookRules.Point(in edge, 0.75f, -0.5f / 32f)), 1);
            Assert.True(LookRules.Bow(in edge).X > edge.Position.X);

            FxInstance[] row = beads.Write(tick).Core;
            Assert.Equal(8, row.Length);
            Assert.All(row, bead => Assert.Equal((float)FxFrame.HaloCore, bead.Frame));
            Assert.InRange(row.Max(bead => bead.Position.X), front - 0.02f, front + 0.001f);
            Assert.InRange(row.Max(bead => bead.Position.Z) - row.Min(bead => bead.Position.Z),
                cuts.Skill.Width * 0.8f, cuts.Skill.Width);
        }

        // Two echoes behind the edge in full; it fades for 0.19 s after the wave has ended.
        Assert.Equal(3, Made().Write(last - 2).Core.Length);
        Assert.NotEmpty(cuts.Write(last + 11).Core);
        Assert.Empty(cuts.Write(last + 12).Core);
    }

    [Fact]
    public void Pieces_Stand_On_Their_Own_Ground()
    {
        // A step up beyond 4.2 m, and a hole before it.
        float? Ground(Vector3 near) => near.X < 3.2f ? 0f : near.X < 4.2f ? null : 0.5f;
        LookBench bench = Bench();
        bench.World.Ground = Ground;

        int clods = 0;
        for (int tick = Strike; tick <= WaveEnd + 20; tick++)
        {
            foreach (FxInstance clod in bench.Write(tick).All.Where(quad => quad.Stretch >= 0f && quad.HalfSize < 0.3f))
            {
                Assert.False(clod.Position.X is > 3.2f and < 4.2f, $"a clod over the hole at {clod.Position.X}");
                float ground = clod.Position.X < 3.2f ? 0f : 0.5f;
                Assert.InRange(clod.Position.Y - ground, -0.06f, 0.5f);
                clods++;
            }
        }

        Assert.True(clods > 20);

        // The edge is left out where its piece has no ground, and lies on the step behind it.
        LookBench alone = Bench();
        (alone.Detail, alone.World.Ground) = (LookDetail.Half, Ground);
        Assert.Contains(Enumerable.Range(Strike, 24), tick => alone.Write(tick).Core.Length == 0);
        Assert.All(bench.Write(WaveEnd).Core, edge => Assert.InRange(edge.Position.Y, 0.53f, 0.62f));

        LookBench fired = Bench();
        fired.World.Ground = Ground;
        FxParticle[] cracks = fired.Play().Particles.Where(particle => particle.Kind == FxParticleKind.Ring).ToArray();
        Assert.InRange(cracks.Length, 9, 11);
        Assert.Contains(cracks, crack => crack.Position.Y > 0.5f);
        Assert.Contains(cracks, crack => crack.Position.Y < 0.1f);
        Assert.All(cracks, crack => Assert.Contains(
            new[] { 0.04f, 0.54f }, height => MathF.Abs(crack.Position.Y - height) < 0.001f));
    }

    [Fact]
    public void Without_A_Direction_There_Is_No_Wave()
    {
        DirectorRig rig = new(new LookTable());
        rig.World.Bodies[1] = new Vector3(0f, 0.5f, 0f);
        rig.Casts.Add(Key, local: true, direction: Vector3.Zero);
        rig.Draw();
        for (int tick = 1; tick <= 60; tick++)
        {
            rig.Step();
            Assert.Equal(0, rig.End);
        }

        Assert.Equal(
            [SkillSound.GroundSlamCast, SkillSound.GroundSlamImpact], rig.Stage.Sounds.Select(sound => sound.Sound));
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
            [SkillSound.GroundSlamCast, SkillSound.GroundSlamImpact], stage.Sounds.Select(sound => sound.Sound));
        (Vector3 direction, float strength, float seconds) = Assert.Single(stage.Kicks);
        Assert.Equal((Vector3.UnitX, 0.60f, 0.20f), (direction, strength, seconds));

        LookBench other = Bench();
        other.Local = false;
        Assert.Empty(other.Play().Kicks);

        Assert.Equal(10, stage.Particles.Count(particle => particle.Kind == FxParticleKind.Spark));
        Assert.Equal(24, stage.Particles.Count(particle => particle.Kind == FxParticleKind.Ash));

        // One torn seam from 0.75 m on: each crack begins where the last one ended.
        FxParticle[] cracks = stage.Particles.Where(particle => particle.Kind == FxParticleKind.Ring).ToArray();
        Assert.Equal(12, cracks.Length);
        Vector3 end = new(0.75f, 0f, 0f);
        for (int i = 0; i < cracks.Length; i++)
        {
            (float sin, float cos) = MathF.SinCos(cracks[i].Rotation - Turn(i));
            Vector3 along = new(cos, 0f, sin);
            float length = cracks[i].StartHalfSize / 0.62f;
            Vector3 start = cracks[i].Position - (along * cracks[i].StartHalfSize);
            Assert.InRange(LookRules.Across(end, start), 0f, 0.05f);
            Assert.Equal(0.62f * 1.12f, length, 3);
            Assert.InRange(MathHelper.RadiansToDegrees(MathF.Abs(MathF.Atan2(sin, cos))), 11.5f, 29.5f);
            Assert.Equal(i % 2 == 0 ? -1 : 1, MathF.Sign(sin));
            end = start + (along * 0.62f);
        }

        DirectorRig rig = new(new LookTable());
        rig.World.Bodies[1] = new Vector3(0f, 0.5f, 0f);
        rig.Casts.Add(Key, local: true);
        List<(SkillSound Sound, int Tick)> heard = [];
        rig.Draw();
        for (int tick = 0; tick <= 48; tick++)
        {
            if (tick > 0)
            {
                rig.Step();
            }

            heard.AddRange(rig.Stage.Sounds.Skip(heard.Count).Select(sound => (sound.Sound, tick)));
        }

        Assert.Equal([(SkillSound.GroundSlamCast, 0), (SkillSound.GroundSlamImpact, Strike)], heard);

        // The light starts at the blow and travels with the front.
        LookBench bench = Bench();
        Assert.False(bench.TryLight(Strike - 1, out _));
        Assert.True(bench.TryLight(Strike, out LookLight light));
        Assert.Equal(4.6f, light.Radius);
        Assert.InRange((light.Colour - (new Vector3(0.90f, 0.62f, 0.34f) * 1.2f)).Length, 0f, 0.01f);
        Assert.Equal(1.2f, light.Place.X, 2);
        Assert.True(bench.TryLight(WaveEnd, out light));
        Assert.Equal(8f, light.Place.X, 2);
        Assert.False(bench.TryLight(WaveEnd + 8, out _));

        bench = Bench();
        Assert.Single(bench.Write(Strike).All, quad => quad.Frame == 28f);
        bench.Flashes = 0f;
        Assert.False(bench.TryLight(Strike, out LookLight dark) && dark.Colour != Vector3.Zero);
        FxInstance[] quads = bench.Write(Strike).All;
        Assert.DoesNotContain(quads, quad => quad.Frame == 28f);
        Assert.NotEmpty(quads);
    }

    // Which way crack i of the seam is turned off the aim by its cell.
    private static float Turn(int i) => SkillCells.Crack(i, 0f).Turn;

    [Fact]
    public void It_Keeps_The_Fight_Visible() => LookRules.Check(Bench);
}
