using Dream.Simulation.Content;
using OpenTK.Mathematics;

namespace Dream.Tests.Acceptance.NewSkills.Support.Seen;

// Which of the eight the server casts at all, asked once and without a scene.
internal static class SeenServer
{
    private static readonly Lazy<IReadOnlyDictionary<string, string>> Refused = new(Ask);

    // Why the server refuses this cast; null when it accepts it. id: who is asking, for the message when the server
    // cannot be asked.
    public static string? Refusal(string skill, string id)
    {
        try
        {
            return Refused.Value.GetValueOrDefault(skill);
        }
        catch (Exception ex)
        {
            Xunit.Assert.Fail($"{id}: the server could not be asked which skills it casts: {ex.Message}");
            return null;
        }
    }

    private static IReadOnlyDictionary<string, string> Ask()
    {
        Dictionary<string, string> refused = [];
        Arena.Run(SeenRun.Id, arena =>
        {
            int number = 0;
            foreach (string key in SeenRun.Skills)
            {
                Fighter caster = arena.Join($"ask-{number++}", SeenRun.Caster);
                bool point = ContentCatalog.Shipped.TryGetSkill(key, out SkillDefinition skill)
                    && skill.Kind is SkillKind.LeapStrike or SkillKind.FallingStar;
                Answer answer = caster.Cast(key, Vector3.UnitX, point ? SeenRun.Caster + new Vector3(3.5f, -0.5f, 0f) : null);
                if (!answer.Accepted)
                {
                    refused[key] = answer.Raw is null ? "no answer" : answer.Reason;
                }

                caster.Leave();
            }
        });
        return refused;
    }
}
