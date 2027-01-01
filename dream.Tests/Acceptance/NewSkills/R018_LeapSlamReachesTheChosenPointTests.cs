using Dream.Simulation.SkillContracts;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Terrain;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

public class R018_LeapSlamReachesTheChosenPointTests
{
    // "Within 0.5 m" of the chosen point is the author's own reading of reaching it.
    private static bool Reached(Vector3 body, Vector3 point) =>
        // 0.3 m up or down is the author's own leniency for a body that has just landed.
        Measure.Flat(body, point) <= 0.5f && Math.Abs(body.Y - Measure.BodyHalf - point.Y) <= 0.3f;

    [NewSkillsAcceptanceFact("R018")]
    public void LeapSlamJumpsToTheChosenPoint()
    {
        Assert.True(Reached(new Vector3(1.2f, 1.5f, 1f), new Vector3(1f, 1f, 1f)), "R018: the measure refuses a body at the point");
        Assert.False(Reached(new Vector3(3f, 1.5f, 1f), new Vector3(1f, 1f, 1f)), "R018: the measure accepts a body 2 m short");

        Arena.Run("R018", arena =>
        {
            // "Up to about 7 m" (specification 2.2), with a lenient metre to each side.
            float range = Dream.Simulation.Content.ContentCatalog.Shipped.TryGetSkill(Site.Leap, out var leap) ? leap.Range : 0f;
            Assert.True(range is >= 6f and <= 8f, $"R018: Leap Slam reaches {range} m, not about 7 m");

            Fighter caster = Site.Caster(arena, 44.5f, 40f);
            List<string> missed = [];

            // Far, near and to the side: a chosen point, not a fixed length.
            foreach (Vector3 point in new[] { Site.Ground(44.5f, 46.5f), Site.Ground(44.5f, 43f), Site.Ground(40.5f, 43f) })
            {
                Site.Again(arena, caster, 44.5f, 40f);
                Way way = Way.MustCast(arena, caster, Site.Leap, point - Site.Ground(44.5f, 40f), point);
                if (!Reached(way.To, point))
                {
                    missed.Add($"aimed at {point}, came down at {way.To}");
                }
            }

            Assert.True(missed.Count == 0, $"R018: Leap Slam did not reach the chosen point: {string.Join("; ", missed)}");
        });
    }
}
