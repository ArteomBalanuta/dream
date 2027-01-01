using Dream.Simulation.Content;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Basics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

// R001: the eight new skills are in the content beside the old three, and the server accepts a cast of each.
public sealed class R001_ElevenSkillsCanBeCastTests
{
    [NewSkillsAcceptanceFact("R001")]
    public void ElevenSkillsStandInTheContentAndTheServerAcceptsTheEight()
    {
        (string Key, string Name)[] wanted = [.. Basic.OldThree, .. Basic.Eight];
        Basic.None("R001: the measure refuses a good example", Problems(
            wanted.ToDictionary(s => s.Key, s => s.Name), Basic.Eight.ToDictionary(s => s.Key, _ => "")));

        Dictionary<string, string> names = ContentCatalog.Shipped.Skills.ToDictionary(row => row.Key, row => row.DisplayName);
        Dictionary<string, string> refused = [];
        Arena.Run("R001", arena =>
        {
            int number = 0;
            foreach ((string key, _) in Basic.Eight.Where(s => names.ContainsKey(s.Key)))
            {
                Fighter caster = arena.Join($"r001-{number++}", Basic.Origin);
                Answer answer = Basic.Cast(caster, Basic.Row("R001", key));
                refused[key] = answer.Accepted ? "" : Basic.Said(answer);
                caster.Leave();
            }
        });

        Basic.None("R001", Problems(names, refused));
    }

    // names: display name by key, of the content. refused: what the server answered to a cast, "" when it accepted it.
    private static List<string> Problems(IReadOnlyDictionary<string, string> names, IReadOnlyDictionary<string, string> refused)
    {
        List<string> problems = [];
        foreach ((string key, string name) in Basic.OldThree.Concat(Basic.Eight))
        {
            if (!names.TryGetValue(key, out string? found) || found != name)
            {
                problems.Add($"the content has no skill {key} called {name}");
            }
        }

        foreach ((string key, _) in Basic.Eight)
        {
            if (!refused.TryGetValue(key, out string? reason) || reason.Length > 0)
            {
                problems.Add($"the server did not accept a cast of {key}: {reason ?? "not tried"}");
            }
        }

        return problems;
    }
}
