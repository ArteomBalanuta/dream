using Dream.Simulation.Content;
using Dream.Simulation.SkillContracts;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Refusals;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

public sealed class R133_FallingStarNeedsAFreePlaceTests
{
    private const string Star = "skill.falling-star";

    private static readonly Vector3 Stand = new(44.5f, 1.5f, 44.5f);

    private readonly record struct Case(string Name, bool MustAccept, bool Accepted, string Reason);

    // A refusal for the place is none of the reasons that have nothing to do with it.
    private static string? Judge(IReadOnlyList<Case> cases)
    {
        string[] others =
        [
            "", CastChecks.Say(CastRefusal.UnknownSkill), CastChecks.Say(CastRefusal.NotInCombat),
            CastChecks.Say(CastRefusal.NotEnoughMana), CastChecks.Say(CastRefusal.OnCooldown),
            CastChecks.Say(CastRefusal.StillCasting),
        ];
        List<string> problems = [];
        foreach (Case c in cases)
        {
            if (c.MustAccept && !c.Accepted)
            {
                problems.Add($"{c.Name}: refused with \"{c.Reason}\"");
            }
            else if (!c.MustAccept && c.Accepted)
            {
                problems.Add($"{c.Name}: accepted");
            }
            else if (!c.MustAccept && others.Contains(c.Reason))
            {
                problems.Add($"{c.Name}: refused, but with \"{c.Reason}\"");
            }
        }

        return problems.Count == 0 ? null : string.Join("; ", problems);
    }

    [NewSkillsAcceptanceFact("R133")]
    public void FallingStar_IsRefusedWithoutGroundSightOrOpenSky()
    {
        Assert.True(
            Judge([new Case("free", true, true, ""), new Case("wall", false, false, "a wall")]) == null,
            "R133: the measure refuses a good example");
        Assert.True(ContentCatalog.Shipped.TryGetSkill(Star, out SkillDefinition skill), "R133: the content has no Falling Star");
        Assert.True(skill.ClearAbove >= 3f, "R133: the content asks for less free height than the 3 m of the roof here");

        // Cells by their corner; the ground is at height 1. Each situation has its own side of the caster.
        Vector3[] roof = [.. from x in Enumerable.Range(37, 3) from z in Enumerable.Range(43, 3) select new Vector3(x, 4, z)];
        Vector3[] wall = [.. from z in Enumerable.Range(42, 6) from y in Enumerable.Range(1, 3) select new Vector3(47, y, z)];

        List<Case> cases = [];
        Arena.Run("R133", arena =>
        {
            Fighter caster = arena.Join("caster", Stand);
            arena.Block(roof);
            arena.Block(wall);

            void Ask(string name, bool mustAccept, Vector3 target)
            {
                caster.Refresh();
                Answer answer = caster.Cast(Star, Vector3.UnitZ, target);
                cases.Add(new Case(name, mustAccept, answer.Accepted, answer.Reason));
            }

            Ask("something solid 3 m above", false, new Vector3(38.5f, 1f, 44.5f));
            Ask("a wall between", false, new Vector3(50.5f, 1f, 44.5f));

            // The map ends at 56, well within the range.
            Ask("no ground", false, new Vector3(44.5f, 1f, 57.5f));

            // Last, as an accepted cast runs on.
            Ask("a free place", true, new Vector3(44.5f, 1f, 50.5f));
        });

        string? problem = Judge(cases);
        Assert.True(problem == null, $"R133: {problem}");
    }
}
