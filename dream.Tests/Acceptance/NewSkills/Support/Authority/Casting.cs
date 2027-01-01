using System.Text.Json.Nodes;
using Dream.Multiplayer.Protocol;
using Dream.Simulation.Content;
using Dream.Simulation.Enemies;
using Dream.Simulation.SkillContracts;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills.Support.Authority;

// What the eight are, where the tests of this unit cast them, and a request sent with its JSON changed by hand.
internal static class Casting
{
    public const string WarCry = "skill.war-cry";

    // War Cry last: what it strengthens would raise the damage of the casts after it.
    public static readonly string[] Eight =
    [
        "skill.whirlwind", "skill.leap-slam", "skill.ground-slam", "skill.dash-strike",
        "skill.multishot", "skill.falling-star", "skill.frost-nova", WarCry
    ];

    // The caster's body centre, on ground that is flat for more than 8 m around.
    public static readonly Vector3 Start = new(44.5f, 1.5f, 44.5f);

    public static SkillDefinition Row(string key)
    {
        Assert.True(ContentCatalog.Shipped.TryGetSkill(key, out SkillDefinition? row), $"the content has no {key}");
        return row!;
    }

    public static bool NeedsTarget(string key) => CastChecks.NeedsTarget(Row(key).Kind);

    // The ground under a body, so many metres ahead (+Z) of it.
    public static Vector3 Ahead(Vector3 body, float metres) => new(body.X, body.Y - 0.5f, body.Z + metres);

    // Sends the request with its payload changed and steps until the server has answered. Start is as in Answer.
    public static Answer SendPayload(Arena arena, Fighter caster, string skill, IPlayerActionPayload payload,
        Action<JsonObject>? change = null, Func<string, string>? raw = null)
    {
        bool ready = caster.IsReady(skill);
        caster.SendChanged(payload, json =>
        {
            if (change != null)
            {
                JsonNode root = JsonNode.Parse(json)!;
                JsonObject? request = Find(root);
                Assert.True(request != null, $"{arena.Late.Id}: no request with a skill key in {json}");
                change(request!);
                json = root.ToJsonString();
            }

            return raw == null ? json : raw(json);
        });

        ulong sequence = caster.Wire.SentActionSequence;
        ulong start = 0;
        for (int i = 0; i < 40; i++)
        {
            arena.Step();
            if (ready && start == 0 && !caster.IsReady(skill))
            {
                start = arena.Tick;
            }

            if (caster.Received<ServerActionMessage>().Select(m => m.Result)
                    .LastOrDefault(r => r.ActionSequence == sequence && r.SessionId == caster.Session.Value) is { } result)
            {
                return new Answer(result.Accepted, result.Rejection?.Reason ?? "", result.Accepted ? start : 0, result);
            }
        }

        return new Answer(false, "", 0, null);
    }

    // The object of an envelope that is the cast request: the one that names the skill.
    public static JsonObject? Find(JsonNode? node)
    {
        if (node is not JsonObject found)
        {
            return null;
        }

        return found.ContainsKey("skillKey") ? found : found.Select(pair => Find(pair.Value)).FirstOrDefault(o => o != null);
    }

    public static EnemyActor[] Enemies(Arena arena, params Vector3[] ground) => [.. ground.Select(at => arena.Enemy(at))];

    // How long the cooldown that began at this tick runs.
    public static int CooldownTicks(Arena arena, Fighter caster, string skill, ulong start)
    {
        for (int ticks = 0; ticks <= 4000; ticks++)
        {
            if ((bool)arena.Late.Call(caster.Seat.Cooldowns, "IsReady", skill, start + (ulong)ticks)!)
            {
                return ticks;
            }
        }

        return int.MaxValue;
    }

    // Lets everything a cast does happen, to past its last mark. A refused one has nothing to do: a few ticks are enough
    // to see that.
    public static void Finish(Arena arena, string skill, Answer answer)
    {
        ulong end = answer.Accepted ? answer.Start + (ulong)SkillTiming.Of(skill).EndTick + 20 : arena.Tick + 4;
        arena.Step((int)Math.Max(1, (long)end - (long)arena.Tick));
    }
}
