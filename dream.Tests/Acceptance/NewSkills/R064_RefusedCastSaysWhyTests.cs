using Dream.Tests.Acceptance.NewSkills.Support.Refusals;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

public sealed class R064_RefusedCastSaysWhyTests
{
    // Each reason gives the player a text of its own. The words are the Mayor's to judge.
    private static string? Judge(IReadOnlyList<Refusal> refusals)
    {
        List<string> problems = [];
        foreach (Refusal r in refusals)
        {
            if (r.Setup != null)
            {
                problems.Add($"{r.Case}: {r.Setup}");
            }
            else if (r.Accepted)
            {
                problems.Add($"{r.Case}: the cast was accepted");
            }
            else if (string.IsNullOrWhiteSpace(r.Reason) || r.Reason == RefusedCasts.UnknownSkill)
            {
                problems.Add($"{r.Case}: the player is told \"{r.Reason}\"");
            }
        }

        foreach (IGrouping<string, Refusal> same in refusals.Where(r => r.Setup == null && !r.Accepted).GroupBy(r => r.Reason))
        {
            if (same.Count() > 1)
            {
                problems.Add($"{string.Join(" and ", same.Select(r => r.Case))} give the same text \"{same.Key}\"");
            }
        }

        return problems.Count == 0 ? null : string.Join("; ", problems);
    }

    [NewSkillsAcceptanceFact("R064")]
    public void RefusedCast_TellsThePlayerADifferentTextForEachReason()
    {
        Refusal good = new("one", null, false, "why", 40, 40, true);
        Assert.True(Judge([good, good with { Case = "two", Reason = "why else" }]) == null, "R064: the measure refuses a good example");
        Assert.True(Judge([good, good with { Case = "two" }]) != null, "R064: the measure accepts one text for two reasons");

        string? problem = Judge(RefusedCasts.All("R064"));
        Assert.True(problem == null, $"R064: {problem}");
    }
}
