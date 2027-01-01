using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Basics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

// R065: a character created just now can cast each of the eight, as its first action and with what it starts with.
public sealed class R065_NewCharacterHasAllSkillsTests
{
    [NewSkillsAcceptanceFact("R065")]
    public void ACharacterCreatedJustNowCanCastEach()
    {
        Basic.None("R065: the measure refuses a good example", Refused(Basic.Eight.ToDictionary(s => s.Key, _ => "")));

        Dictionary<string, string> answers = [];
        Arena.Run("R065", arena =>
        {
            int number = 0;
            foreach ((string key, _) in Basic.Eight)
            {
                // A new name is a new character. Nothing is refilled, given or learned before the cast.
                Fighter fresh = arena.Join($"r065-{number++}", Basic.Origin);
                Answer answer = Basic.Cast(fresh, Basic.Row("R065", key));
                answers[key] = answer.Accepted ? "" : Basic.Said(answer);
                fresh.Leave();
            }
        });

        Basic.None("R065", Refused(answers));
    }

    // answers: by key, "" when the server accepted the cast.
    private static List<string> Refused(IReadOnlyDictionary<string, string> answers) =>
        [.. Basic.Eight
            .Where(s => !answers.TryGetValue(s.Key, out string? answer) || answer.Length > 0)
            .Select(s => $"a new character cannot cast {s.Key}: {answers.GetValueOrDefault(s.Key, "not tried")}")];
}
