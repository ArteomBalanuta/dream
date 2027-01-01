using Dream.Simulation.Content;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Refusals;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

public sealed class R032_WarCryStrengthensForSomeSecondsTests
{
    // What a Bolt does before the cry, right after its strike, near the end of its seconds and after them.
    private readonly record struct Amounts(int Before, int AfterStrike, int NearTheEnd, int After);

    private static string? Judge(Amounts a) =>
        a.AfterStrike <= a.Before ? $"no strengthening after the strike: a Bolt did {a.AfterStrike}, {a.Before} before"
        : a.NearTheEnd <= a.Before ? $"the strengthening ended early: a Bolt did {a.NearTheEnd}, {a.Before} before"
        : Math.Abs(a.After - a.Before) > 1 ? $"the strengthening did not end: a Bolt did {a.After}, {a.Before} before"
        : null;

    [NewSkillsAcceptanceFact("R032")]
    public void WarCry_StrengthensForItsSeconds_AndThenNoMore()
    {
        Assert.True(Judge(new Amounts(120, 150, 150, 120)) == null, "R032: the measure refuses a good example");
        SkillDefinition skill = WarCry.Skill("R032");

        Arena.Run("R032", arena =>
        {
            WarCry cry = new(arena);
            int before = cry.Bolt();
            ulong start = cry.Cry();
            cry.StepPastStrike(skill, start);
            int afterStrike = cry.Bolt();

            // 16 ticks before the seconds are up, counted from the cast, so that either start of the count passes.
            cry.StepTo(start + (ulong)(skill.StrengthenTicks - 16));
            int nearTheEnd = cry.Bolt();
            cry.StepTo(WarCry.OverAt(skill, start));
            string? problem = Judge(new Amounts(before, afterStrike, nearTheEnd, cry.Bolt()));
            Assert.True(problem == null, $"R032: {problem}");
        });
    }
}
