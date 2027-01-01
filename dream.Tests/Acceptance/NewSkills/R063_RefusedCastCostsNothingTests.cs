using Dream.Tests.Acceptance.NewSkills.Support.Refusals;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

public sealed class R063_RefusedCastCostsNothingTests
{
    // 3 mana: what may regenerate while the answer is awaited. Every cost is several times that.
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
            else if (r.Reason == RefusedCasts.UnknownSkill)
            {
                problems.Add($"{r.Case}: refused as an unknown skill");
            }
            else if (r.ManaAfter < r.ManaBefore || r.ManaAfter > r.ManaBefore + 3)
            {
                problems.Add($"{r.Case}: mana went from {r.ManaBefore} to {r.ManaAfter}");
            }
            else if (!r.CooldownKept)
            {
                problems.Add($"{r.Case}: the cooldown changed");
            }
        }

        return problems.Count == 0 ? null : string.Join("; ", problems);
    }

    [NewSkillsAcceptanceFact("R063")]
    public void RefusedCast_LeavesManaAndCooldownAsTheyWere()
    {
        Refusal good = new("good", null, false, "why", 40, 40, true);
        Assert.True(Judge([good]) == null, "R063: the measure refuses a good example");
        Assert.True(Judge([good with { ManaAfter = 15 }]) != null, "R063: the measure accepts a cast that cost mana");

        string? problem = Judge(RefusedCasts.All("R063"));
        Assert.True(problem == null, $"R063: {problem}");
    }
}
