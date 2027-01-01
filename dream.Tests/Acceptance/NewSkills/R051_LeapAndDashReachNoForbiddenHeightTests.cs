using Dream.Simulation.SkillContracts;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Terrain;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

public class R051_LeapAndDashReachNoForbiddenHeightTests
{
    // A quarter of a metre above a jump's height, for rounding: the author's own.
    private static bool NoHigherThanAJump(IReadOnlyList<Vector3> path, float jump) => Measure.Rise(path) <= jump + 0.25f;

    // A block of two by two cells under the far end, two high: higher than a jump, with no step up to it.
    private static Vector3[] Stand(int first) =>
        [.. from x in Enumerable.Range(43, 3)
            from y in Enumerable.Range(1, 2)
            from z in Enumerable.Range(first, 3)
            select new Vector3(x, y, z)];

    [NewSkillsAcceptanceFact("R051")]
    public void LeapAndDashRiseNoHigherThanAJump()
    {
        Assert.True(NoHigherThanAJump([Site.Body(0f, 0f), new Vector3(0f, 2.5f, 1f), Site.Body(0f, 2f)], 1.2f), "R051: the measure refuses a way as high as a jump");
        Assert.False(NoHigherThanAJump([Site.Body(0f, 0f), new Vector3(0f, 3.5f, 1f)], 1.2f), "R051: the measure accepts a way 2 m up");

        Arena.Run("R051", arena =>
        {
            Fighter caster = Site.Caster(arena, 44.5f, 40f);
            float jump = Way.JumpHeight(arena, caster);
            Assert.True(jump < 2f, $"R051: a jump rises {jump:0.00} m, so blocks two high are no test");
            List<string> wrong = [];
            void Check(string what, Way way)
            {
                if (!NoHigherThanAJump(way.Path, jump))
                {
                    wrong.Add($"{what}: rose {Measure.Rise(way.Path):0.00} m");
                }
            }

            // Open ground: the arc of the way itself.
            foreach (string skill in new[] { Site.Leap, Site.Dash })
            {
                Site.Again(arena, caster, 44.5f, 40f);
                Way open = Way.MustCast(arena, caster, skill, Vector3.UnitZ, skill == Site.Leap ? Site.Ground(44.5f, 46f) : null);
                // At least 4 m on open ground: under both "about 5 m" of the dash and the point 6 m away (the author's own).
                Assert.True(Measure.Flat(open.From, open.To) >= 4f, $"R051: {skill} moved the body only {Measure.Flat(open.From, open.To):0.00} m on open ground");
                Check($"{skill} on open ground", open);
            }

            arena.Block(Stand(44));

            // Its top is too high to land on, so the server may refuse it (D-17).
            Site.Again(arena, caster, 44.5f, 40f);
            Check("a leap onto blocks two high", Way.Cast(arena, caster, Site.Leap, Vector3.UnitZ, new Vector3(44.5f, 3f, 45.5f)));
            Site.Again(arena, caster, 44.5f, 40f);
            Check("a dash into blocks two high", Way.Cast(arena, caster, Site.Dash, Vector3.UnitZ));

            Assert.True(wrong.Count == 0, $"R051: a way reached higher than a jump of {jump:0.00} m: {string.Join("; ", wrong)}");
        });
    }
}
