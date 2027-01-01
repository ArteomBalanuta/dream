using Dream.Rendering.Effects;
using Dream.Rendering.SkillEffects;
using Dream.Tests.Rendering.SkillEffects.Support;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.SkillEffects;

// The settings of flashes and of standing still, and the lights beside those of the fires.
public class SkillSettingsTests
{
    private const float StarCell = 28f;

    public static TheoryData<string> Skills => new(Crowd.Keys);

    [Theory]
    [MemberData(nameof(Skills))]
    public void Without_Flashes_Every_Mark_Stays(string key)
    {
        foreach (LookDetail detail in Enum.GetValues<LookDetail>())
        {
            LookBench lit = SkillLookTests.Bench(key), dark = SkillLookTests.Bench(key);
            (lit.Detail, dark.Detail, dark.Flashes) = (detail, detail, 0f);
            for (int tick = 0; tick <= lit.LastTick + 8; tick++)
            {
                FxInstance[] all = lit.Write(tick).All;
                Assert.Equal(all.Where(quad => quad.Frame != StarCell), dark.Write(tick).All);
            }

            FakeStage with = lit.Play(), without = dark.Play();
            Assert.Equal(with.Particles, without.Particles);
            Assert.Equal(with.Sounds, without.Sounds);
            Assert.Equal(with.Kicks, without.Kicks);
        }

        // Steady lights stay; the flashes are not handed over.
        LookBench bright = SkillLookTests.Bench(key), none = SkillLookTests.Bench(key);
        none.Flashes = 0f;
        for (int tick = 0; tick <= bright.LastTick + 8; tick++)
        {
            bool had = bright.TryLight(tick, out LookLight light);
            bool has = none.TryLight(tick, out LookLight left) && left.Colour != Vector3.Zero;
            bool steady = key is "skill.whirlwind" or "skill.dash-strike" or "skill.war-cry" ||
                (key == "skill.falling-star" && tick < 56);
            Assert.Equal(had && steady, has);
            if (has)
            {
                Assert.Equal(light, left);
            }
        }
    }

    [Theory]
    [MemberData(nameof(Skills))]
    public void Nothing_Pulses_When_Still(string key)
    {
        DirectorRig first = Still(key, 1d), later = Still(key, 12345.678d);
        for (int tick = 0; tick <= 90; tick++)
        {
            if (tick == 0)
            {
                first.Draw();
                later.Draw();
            }
            else
            {
                first.Clock += 1d / 64d;
                later.Clock += 1d / 64d;
                first.Step();
                later.Step();
            }

            Assert.Equal(first.Quads.Take(first.End), later.Quads.Take(later.End));
        }

        Assert.Equal(first.Stage.Lights, later.Stage.Lights);
        Assert.Empty(first.Faults);
    }

    [Theory]
    [MemberData(nameof(Skills))]
    public void No_Light_Is_Taken_For_A_Fire(string key)
    {
        DirectorRig rig = Still(key, 1d);
        rig.Draw();
        for (int tick = 0; tick <= 90; tick++)
        {
            rig.Step();
        }

        // The skill's own lights and that of the aura.
        Assert.Contains(rig.Stage.Lights, light => light.Radius == 3.2f);
        Assert.Contains(rig.Stage.Lights, light => light.Radius != 3.2f);
        Assert.All(rig.Stage.Lights, light => Assert.False(
            FireFlicker.TryClassifyRadius(light.Radius, out _), $"a light of radius {light.Radius}"));
    }

    // One own cast with an aura, under Still.
    private static DirectorRig Still(string key, double clock)
    {
        DirectorRig rig = new(new LookTable()) { Still = true, Clock = clock };
        Crowd.Fill(rig, 1, _ => key);
        rig.Casts.Strengthen(1, 1f, 10f, local: true);
        return rig;
    }
}
