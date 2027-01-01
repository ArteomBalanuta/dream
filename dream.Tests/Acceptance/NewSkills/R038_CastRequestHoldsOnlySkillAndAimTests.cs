using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Authority;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

// R038: to cast, a client sends only the skill and an aim direction or a target point.
public sealed class R038_CastRequestHoldsOnlySkillAndAimTests
{
    private const string Id = "R038";

    [NewSkillsAcceptanceFact(Id)]
    public void ARequestOfSkillAndAimIsEnoughAndStatesNoResult()
    {
        const string Good = """{"$type":"skill.use","skillKey":"skill.a","aimDirection":{"x":0,"y":0,"z":1},"targetPoint":null,"commandSequence":12}""";
        Assert.True(Faults(Parse(Good), "skill.a").Count == 0, $"{Id}: the measure refuses a request of skill, aim and a number");
        foreach (string bad in new[] { "\"damage\":5", "\"cost\":0", "\"targetId\":{\"id\":3}", "\"critical\":true", "\"charge\":0.5", "\"hits\":[]" })
        {
            Assert.True(Faults(Parse(Good[..^1] + "," + bad + "}"), "skill.a").Count == 1, $"{Id}: the measure takes {bad}");
        }

        Arena.Run(Id, arena =>
        {
            Fighter caster = arena.Join("asker", Casting.Start);
            Vector3 aim = Vector3.UnitZ;
            Vector3 point = Casting.Ahead(Casting.Start, 4f);
            List<string> failed = [];
            foreach (string skill in Casting.Eight)
            {
                caster.Place(Casting.Start);
                caster.Refresh();
                bool needsPoint = Casting.NeedsTarget(skill);
                JsonObject? sent = null;
                Answer answer = Casting.SendPayload(arena, caster, skill,
                    Fighter.Request(Id, skill, aim, needsPoint ? point : null),
                    request => sent = (JsonObject)request.DeepClone());

                failed.AddRange(Faults(sent!, skill).Select(f => $"{skill}: {f}"));
                if (needsPoint && !sent!.Any(pair => IsAt(pair.Value, point)))
                {
                    failed.Add($"{skill}: the request has no place for a target point: {sent!.ToJsonString()}");
                }

                if (!answer.Accepted)
                {
                    failed.Add($"{skill}: the server did not take the request: {(answer.Raw == null ? "no answer" : answer.Reason)}");
                }

                Casting.Finish(arena, skill, answer);
            }

            Assert.True(failed.Count == 0, $"{Id}: {string.Join("; ", failed)}");
        });
    }

    private static JsonObject Parse(string json) => (JsonObject)JsonNode.Parse(json)!;

    private static bool IsVector(JsonNode? value) =>
        value is JsonObject vector && vector.Count == 3 && new[] { "x", "y", "z" }.All(axis => vector[axis] is JsonValue);

    private static bool IsAt(JsonNode? value, Vector3 point) =>
        IsVector(value) && new Vector3((float)value!["x"]!, (float)value["y"]!, (float)value["z"]!) == point;

    // Beside its kind a request may hold the skill, vectors and whole numbers whose names state no result.
    private static List<string> Faults(JsonObject request, string skill)
    {
        List<string> found = [];
        if ((string?)request["skillKey"] != skill)
        {
            found.Add($"the request does not name {skill}");
        }

        foreach ((string name, JsonNode? value) in request)
        {
            bool whole = value is JsonValue number && Regex.IsMatch(number.ToJsonString(), "^-?[0-9]+$")
                && !Regex.IsMatch(name, "damage|heal|cost|mana|cooldown|hit|amount|position|origin", RegexOptions.IgnoreCase);
            if (name is not ("$type" or "skillKey") && value != null && !IsVector(value) && !whole)
            {
                found.Add($"the request carries {name}: {value.ToJsonString()}");
            }
        }

        return found;
    }
}
