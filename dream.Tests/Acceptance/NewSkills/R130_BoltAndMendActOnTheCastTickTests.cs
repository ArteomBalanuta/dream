using Dream.Tests.Acceptance.NewSkills.Support.Basics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

// R130 (D-15): Bolt and Mend keep taking effect on the tick of the cast and have no marks; Cleave strikes in its window.
public sealed class R130_BoltAndMendActOnTheCastTickTests
{
    // The first and last tick of the effect after the start: Cleave's window is that of the base.
    private static readonly (string Key, int First, int Last)[] Base =
        [("skill.cleave", 8, 14), ("skill.bolt", 0, 0), ("skill.mend", 0, 0)];

    [NewSkillsAcceptanceFact("R130")]
    public void BoltAndMendTakeEffectOnTheTickOfTheCast()
    {
        IReadOnlyList<Outcome> played = OldSkills.Play("R130");
        string[] timed = [.. new[] { "skill.bolt", "skill.mend" }.Where(key => Basic.Row("R130", key).Timing.HasMarks)];

        // The measure refuses a Bolt that hits one tick later, and a Bolt that was given marks.
        Assert.NotEmpty(Problems([.. played.Select(o => o.Key == "skill.bolt" ? o with { Ticks = [1] } : o)], []));
        Assert.NotEmpty(Problems(played, ["skill.bolt"]));

        Basic.None("R130", Problems(played, timed));
    }

    private static List<string> Problems(IReadOnlyList<Outcome> played, IReadOnlyList<string> timed)
    {
        List<string> problems = [.. timed.Select(key => $"{key} has marks in the content")];
        foreach ((string key, int first, int last) in Base)
        {
            Outcome? outcome = played.FirstOrDefault(o => o.Key == key);
            if (outcome is not { Accepted: true })
            {
                problems.Add($"{key} was not accepted: {outcome?.Reason}");
            }
            else if (outcome.Ticks.Length != 1 || outcome.Ticks[0] < first || outcome.Ticks[0] > last)
            {
                problems.Add($"{key} took effect {outcome.Ticks.Length} times, at ticks [{string.Join(", ", outcome.Ticks)}] after the start "
                    + $"instead of once from {first} to {last}");
            }
        }

        return problems;
    }
}
