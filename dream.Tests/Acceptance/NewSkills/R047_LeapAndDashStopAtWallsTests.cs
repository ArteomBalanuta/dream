using Dream.Simulation.SkillContracts;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Terrain;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

public class R047_LeapAndDashStopAtWallsTests
{
    // A wall two high across the way, 3 m ahead of a body that starts at z 40. Its near face is at z 43.
    private const int WallZ = 43;

    // Before the wall, and at least a metre on the way to it (D-17: the way ends at the last free place before it).
    private static bool StoppedAtTheWall(Vector3 body) => body.Z >= 41f && body.Z <= WallZ - Measure.BodyHalf + 0.15f;

    [NewSkillsAcceptanceFact("R047")]
    public void LeapAndDashStopBeforeAWall()
    {
        Assert.True(StoppedAtTheWall(Site.Body(44.5f, 42.4f)), "R047: the measure refuses a body before the wall");
        Assert.False(StoppedAtTheWall(Site.Body(44.5f, 45f)), "R047: the measure accepts a body behind the wall");

        List<string> wrong = [];
        foreach (string skill in new[] { Site.Leap, Site.Dash })
        {
            foreach (bool duringTheWay in new[] { false, true })
            {
                Arena.Run("R047", arena =>
                {
                    Fighter caster = Site.Caster(arena, 44.5f, 40f);
                    bool built = false;
                    void Build()
                    {
                        arena.Block(Site.Across(WallZ, high: 2));
                        built = true;
                    }

                    if (!duringTheWay)
                    {
                        Build();
                    }

                    Way way = Way.MustCast(arena, caster, skill, Vector3.UnitZ, skill == Site.Leap ? Site.Ground(44.5f, 46f) : null,
                        path =>
                        {
                            // Built as soon as the body has left its place.
                            if (!built && path[^1].Z > 40.2f)
                            {
                                Assert.True(path[^1].Z < WallZ - Measure.BodyHalf, $"R047: {skill} moved {path[^1].Z - 40f:0.00} m in its first tick");
                                Build();
                            }
                        });
                    string when = duringTheWay ? "a wall built during the way" : "a wall";
                    if (!built)
                    {
                        wrong.Add($"{skill}, {when}: the body never set out, it is at {way.To}");
                    }
                    else if (!StoppedAtTheWall(way.To) || way.Path.Any(p => p.Z > WallZ))
                    {
                        wrong.Add($"{skill}, {when}: ended at {way.To}, farthest z {way.Path.Max(p => p.Z):0.00}");
                    }
                });
            }
        }

        Assert.True(wrong.Count == 0, $"R047: a way did not stop at the wall at z {WallZ}: {string.Join("; ", wrong)}");
    }
}
