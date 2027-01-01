using Dream.Simulation.SkillContracts;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Terrain;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

public class R022_DashStrikeLungesAboutFiveMetresTests
{
    // "About 5 m" (specification 2.4) with a lenient metre to each side; half a metre beside the aim is the author's own.
    private static bool AboutFiveAlongTheAim(Vector3 from, Vector3 to, Vector3 aim)
    {
        (float along, float beside) = Measure.FromAim(from, to, aim);
        return along is >= 4f and <= 6f && beside <= 0.5f;
    }

    [NewSkillsAcceptanceFact("R022")]
    public void DashStrikeIsALowFastLungeAlongTheAim()
    {
        Assert.True(AboutFiveAlongTheAim(Vector3.Zero, new Vector3(0.1f, 0f, 5f), Vector3.UnitZ), "R022: the measure refuses a good dash");
        Assert.False(AboutFiveAlongTheAim(Vector3.Zero, new Vector3(5f, 0f, 0f), Vector3.UnitZ), "R022: the measure accepts a dash beside the aim");
        Assert.True(Measure.SpeedPerTick([Vector3.Zero, new Vector3(0f, 0f, 0.3f), new Vector3(0f, 0f, 0.6f)]) > 0.29f, "R022: the measure of speed is wrong");

        Arena.Run("R022", arena =>
        {
            Fighter caster = Site.Caster(arena, 44.5f, 40f);
            float sprint = Way.SprintPerTick(arena, caster);
            Site.Again(arena, caster, 44.5f, 44.5f);
            float jump = Way.JumpHeight(arena, caster);
            List<string> wrong = [];
            foreach (Vector3 aim in new[] { Vector3.UnitZ, Vector3.UnitX, new Vector3(-1f, 0f, -1f) })
            {
                Site.Again(arena, caster, 44.5f, 44.5f);
                Way way = Way.MustCast(arena, caster, Site.Dash, aim);
                (float along, float beside) = Measure.FromAim(way.From, way.To, aim);
                if (!AboutFiveAlongTheAim(way.From, way.To, aim))
                {
                    wrong.Add($"aim {aim}: {along:0.00} m along and {beside:0.00} m beside it");
                }

                float speed = Measure.SpeedPerTick(way.Path);
                if (speed <= sprint)
                {
                    wrong.Add($"aim {aim}: {speed:0.000} m a tick, a sprint makes {sprint:0.000}");
                }

                // Low: the plan's bar is the height of a jump, measured above.
                if (Measure.Rise(way.Path) > jump)
                {
                    wrong.Add($"aim {aim}: rose {Measure.Rise(way.Path):0.00} m, a jump rises {jump:0.00}");
                }
            }

            Assert.True(wrong.Count == 0, $"R022: Dash Strike is no low, fast lunge of about 5 m: {string.Join("; ", wrong)}");
        });
    }
}
