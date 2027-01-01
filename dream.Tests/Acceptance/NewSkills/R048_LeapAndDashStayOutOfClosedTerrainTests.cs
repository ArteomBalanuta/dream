using Dream.Simulation.SkillContracts;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Terrain;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

// Closed terrain is what a body cannot stand in or walk through: beyond the edge of the map, and blocks piled higher
// than a jump.
public class R048_LeapAndDashStayOutOfClosedTerrainTests
{
    private const int PileZ = 43;

    private static bool BeforeThePile(Vector3 body) => body.Z <= PileZ - Measure.BodyHalf + 0.15f;

    // Player.EdgeMargin at the base: the body's centre stays this far inside the map.
    private static bool OnTheMap(Vector3 body, int width, int depth) =>
        body.X >= 0.49f && body.X <= width - 0.49f && body.Z >= 0.49f && body.Z <= depth - 0.49f && body.Y > 1f;

    [NewSkillsAcceptanceFact("R048")]
    public void LeapAndDashDoNotCrossClosedTerrain()
    {
        Assert.True(BeforeThePile(Site.Body(44.5f, 42.4f)), "R048: the measure refuses a body before the pile");
        Assert.False(BeforeThePile(Site.Body(44.5f, 46f)), "R048: the measure accepts a body behind the pile");
        Assert.True(OnTheMap(Site.Body(44.5f, 55.5f), 56, 56), "R048: the measure refuses a body at the edge");
        Assert.False(OnTheMap(Site.Body(44.5f, 57f), 56, 56), "R048: the measure accepts a body beyond the edge");

        Arena.Run("R048", arena =>
        {
            Fighter caster = Site.Caster(arena, 44.5f, 40f);
            arena.Block(Site.Across(PileZ, high: 4, deep: 2));
            List<string> wrong = [];
            foreach (string skill in new[] { Site.Leap, Site.Dash })
            {
                Site.Again(arena, caster, 44.5f, 40f);
                Way way = Way.MustCast(arena, caster, skill, Vector3.UnitZ, skill == Site.Leap ? Site.Ground(44.5f, 46.5f) : null);
                // At least a metre on the way, so that standing still does not pass (the author's own; D-17).
                if (way.To.Z < 41f || way.Path.Any(p => !BeforeThePile(p)))
                {
                    wrong.Add($"{skill} into a pile: ended at {way.To}, farthest z {way.Path.Max(p => p.Z):0.00}");
                }
            }

            int width = arena.World.Map.Width;
            int depth = arena.World.Map.Depth;
            float near = depth - 4f;

            Site.Again(arena, caster, 44.5f, near);
            Way dash = Way.MustCast(arena, caster, Site.Dash, Vector3.UnitZ);
            if (dash.To.Z < near + 1f || dash.Path.Any(p => !OnTheMap(p, width, depth)))
            {
                wrong.Add($"the dash at the edge: ended at {dash.To}");
            }

            // There is no ground at this point, so the server may refuse it (D-17) or end the leap on the map.
            Site.Again(arena, caster, 44.5f, near);
            Way leap = Way.Cast(arena, caster, Site.Leap, Vector3.UnitZ, Site.Ground(44.5f, depth + 2f));
            if (leap.Path.Any(p => !OnTheMap(p, width, depth)))
            {
                wrong.Add($"the leap over the edge: ended at {leap.To}");
            }

            Assert.True(wrong.Count == 0, $"R048: a way crossed closed terrain: {string.Join("; ", wrong)}");
        });
    }
}
