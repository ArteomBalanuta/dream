using Dream.Rendering.Effects;
using Dream.Rendering.SkillEffects;
using Dream.Tests.Rendering.SkillEffects.Support;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.SkillEffects;

// War Cry: the shout at tick 14, over at 56. Nothing of it hits, so it stays at the caster.
public class WarCryLookTests
{
    private const string Key = "skill.war-cry";
    private const int Shout = 14, End = 56;
    private const float Widest = 1.3f;

    private static readonly Vector3 BloodGold = new(0.78f, 0.35f, 0.15f);

    private static LookBench Bench() => new(Key);

    private static IEnumerable<FxInstance> Rings(IEnumerable<FxInstance> quads) =>
        quads.Where(quad => quad.Stretch < 0f && quad.Frame == (float)FxFrame.Ring);

    private static IEnumerable<FxInstance> Flames(IEnumerable<FxInstance> quads) =>
        quads.Where(quad => quad.Stretch >= 0f);

    // The radius of the bright line of a ring quad.
    private static float Radius(in FxInstance quad) => quad.HalfSize * 21f / 32f;

    private static int Red(in FxInstance quad) => (byte)quad.Color;

    [Fact]
    public void It_Stays_Small()
    {
        Vector3 feet = new(3f, 0f, -2f);
        foreach (LookDetail detail in Enum.GetValues<LookDetail>())
        {
            LookBench bench = new(Key) { Path = _ => feet, Detail = detail };
            for (int tick = 0; tick <= End + 40; tick++)
            {
                (_, FxInstance[] all) = bench.Write(tick);
                Assert.All(Rings(all), quad =>
                {
                    Assert.InRange(Radius(in quad), 0.34f, Widest + 0.001f);
                    Assert.InRange(LookRules.Across(feet, quad.Position), 0f, 0.001f);
                });
                Assert.All(Flames(all), quad =>
                {
                    Assert.InRange(LookRules.Across(feet, quad.Position), 0.4f, Widest);
                    Assert.InRange(quad.Position.Y, 0f, 1.2f);
                });
            }
        }

        LookBench day = Bench(), night = Bench();
        night.Night = 1f;
        FxInstance[] bright = Rings(day.Write(Shout + 16).All).ToArray();
        FxInstance[] dim = Rings(night.Write(Shout + 16).All).ToArray();
        Assert.Equal(2, bright.Length);
        Assert.Equal(2, dim.Length);
        foreach ((FxInstance byDay, FxInstance byNight) in bright.Zip(dim))
        {
            Assert.InRange(Red(byNight), 1, (int)(Red(byDay) * 0.6f));
            Assert.True(byDay.Color >> 24 > 0, "covers by day");
            Assert.Equal(0u, byNight.Color >> 24);
        }
    }

    [Fact]
    public void Two_Rings_Run_Out_One_After_The_Other()
    {
        LookBench bench = Bench();
        Assert.Empty(bench.Write(Shout - 1).All);

        FxInstance first = Assert.Single(Rings(bench.Write(Shout).All));
        Assert.Equal(0.35f, Radius(in first), 0.01f);

        FxInstance[] both = Rings(bench.Write(Shout + 16).All).ToArray();
        Assert.Equal(1.06f, Radius(in both[0]), 0.02f);
        Assert.Equal(0.69f, Radius(in both[1]), 0.02f);

        Assert.Single(Rings(bench.Write(Shout + 36).All));
        Assert.Empty(bench.Write(End).All);

        // The shout comes where the marks put it.
        bench = Bench();
        bench.Marks = [30f / 64f, 70f / 64f];
        Assert.Empty(bench.Write(29).All);
        Assert.NotEmpty(Rings(bench.Write(31).All));
    }

    [Theory]
    [InlineData((int)LookDetail.Full, 9)]
    [InlineData((int)LookDetail.Half, 6)]
    [InlineData((int)LookDetail.Core, 0)]
    public void A_Crown_Of_Flames_Stands_Around_The_Body(int detail, int flames)
    {
        LookBench bench = Bench();
        bench.Detail = (LookDetail)detail;

        (FxInstance[] core, FxInstance[] all) = bench.Write(Shout + 16);

        Assert.Equal(2, core.Length);
        Assert.Equal(flames, Flames(all).Count());
        Assert.All(Flames(all), quad => Assert.Equal(0.11f, quad.HalfSize));
        Assert.Empty(Flames(bench.Write(Shout + 41).All));
    }

    [Fact]
    public void At_The_Least_Room_One_Ring_Of_Beads_Is_Left()
    {
        LookBench bench = Bench();
        bench.Room = LookRoom.Least;

        FxInstance[] core = bench.Write(Shout + 16).Core;

        Assert.Equal(8, core.Length);
        Assert.All(core, quad => Assert.Equal(1.06f, LookRules.Across(Vector3.Zero, quad.Position), 0.02f));
    }

    [Fact]
    public void Sounds_Push_And_Light_Are_Those_Of_The_Design()
    {
        DirectorRig rig = new(new LookTable());
        rig.World.Bodies[1] = new Vector3(0f, 0.5f, 0f);
        rig.Casts.Add(Key, local: true);
        rig.Draw();
        Assert.Equal(SkillSound.WarCryCast, Assert.Single(rig.Stage.Sounds).Sound);
        rig.Run((Shout - 1) / 64f);
        Assert.Single(rig.Stage.Sounds);
        Assert.Empty(rig.Stage.Particles);
        rig.Step();
        Assert.Equal([SkillSound.WarCryCast, SkillSound.WarCryArrive], rig.Stage.Sounds.Select(sound => sound.Sound));
        Assert.Empty(rig.Stage.Kicks);
        Assert.Empty(rig.Faults);

        // Sixteen embers rise at the shout.
        Assert.Equal(16, rig.Stage.Particles.Count);
        Assert.All(rig.Stage.Particles, ember =>
        {
            Assert.Equal(FxParticleKind.Ember, ember.Kind);
            Assert.True(ember.Velocity.Y > 0f, "rising");
            Assert.InRange(LookRules.Across(Vector3.Zero, ember.Position), 0f, 0.56f);
        });

        // A glow that rises over 0.15 s and is gone after 0.6 s; it is no flash.
        LookBench bench = Bench();
        bench.Flashes = 0f;
        Assert.False(bench.TryLight(Shout - 1, out _));
        Assert.True(bench.TryLight(Shout + 4.8f, out LookLight light));
        Assert.InRange((light.Colour - (BloodGold * 0.5f)).Length, 0f, 0.01f);
        Assert.True(bench.TryLight(Shout + 9.6f, out light));
        Assert.Equal(4.2f, light.Radius);
        Assert.InRange((light.Colour - BloodGold).Length, 0f, 0.01f);
        Assert.InRange(LookRules.Across(Vector3.Zero, light.Place), 0f, 0.01f);
        Assert.False(bench.TryLight(Shout + 39, out _));
    }

    [Fact]
    public void It_Keeps_The_Fight_Visible() => LookRules.Check(Bench);
}
