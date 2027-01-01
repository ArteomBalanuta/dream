using Dream.Simulation.SkillContracts;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Terrain;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

public class R049_LeapAndDashEndOutsideBlocksTests
{
    // Three wide around x 44.5, over the rows first..first+1.
    private static Vector3[] Heap(int first, int high) =>
        [.. from x in Enumerable.Range(43, 3)
            from y in Enumerable.Range(1, high)
            from z in Enumerable.Range(first, 2)
            select new Vector3(x, y, z)];

    [NewSkillsAcceptanceFact("R049")]
    public void LeapAndDashLeaveNobodyInABlock()
    {
        Vector3 block = new(44f, 1f, 45f);
        Assert.True(Measure.Inside(Site.Body(44.5f, 45.5f), block), "R049: the measure does not see a body inside a block");
        Assert.False(Measure.Inside(Site.Body(44.5f, 44.5f), block), "R049: the measure calls a body beside a block inside it");
        Assert.False(Measure.Inside(new Vector3(44.5f, 2.5f, 45.5f), block), "R049: the measure calls a body on a block inside it");

        List<string> wrong = [];

        // The blocks stand where the way would end, before the cast or from the moment the body has set out.
        foreach ((string skill, int high, bool duringTheWay) in new[]
        {
            (Site.Leap, 2, false), (Site.Leap, 2, true), (Site.Dash, 1, false), (Site.Dash, 1, true), (Site.Dash, 2, true)
        })
        {
            Arena.Run("R049", arena =>
            {
                Fighter caster = Site.Caster(arena, 44.5f, 40f);
                // A way on open ground first: the skill is there and moves the body.
                Way open = Way.MustCast(arena, caster, skill, Vector3.UnitZ, skill == Site.Leap ? Site.Ground(44.5f, 46f) : null);
                // At least 4 m on open ground: under both "about 5 m" of the dash and the point 6 m away (the author's own).
                Assert.True(Measure.Flat(open.From, open.To) >= 4f, $"R049: {skill} moved the body only {Measure.Flat(open.From, open.To):0.00} m on open ground");

                Site.Again(arena, caster, 44.5f, 40f);
                Vector3[] heap = Heap(skill == Site.Leap ? 45 : 44, high);
                bool built = false;
                void Build()
                {
                    arena.Block(heap);
                    built = true;
                }

                if (!duringTheWay)
                {
                    Build();
                }

                // A place inside a block may be refused (D-17).
                Way way = Way.Cast(arena, caster, skill, Vector3.UnitZ, skill == Site.Leap ? Site.Ground(44.5f, 46f) : null,
                    path =>
                    {
                        if (!built && path[^1].Z > 40.2f)
                        {
                            Build();
                        }
                    });
                string what = $"{skill}, {high} high{(duringTheWay ? ", built during the way" : "")}";
                if (duringTheWay && !built)
                {
                    wrong.Add($"{what}: the body never set out");
                }
                else if (Measure.InsideAny(way.To, heap))
                {
                    wrong.Add($"{what}: ended in a block at {way.To}");
                }
            });
        }

        Assert.True(wrong.Count == 0, $"R049: a way left the body inside a block: {string.Join("; ", wrong)}");
    }
}
