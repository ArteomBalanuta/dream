using Dream.Multiplayer.Protocol;
using Dream.Simulation.SkillContracts;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Authority;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

// R039: the server refuses a cast whose aim direction or target point is not finite. Only the one a skill uses is
// asked for: CastChecks does not look at the other.
public sealed class R039_NonFiniteAimIsRefusedTests
{
    private const string Id = "R039";

    // Stands in the request for the number that is then written by hand.
    private const float Mark = 7777f;

    [NewSkillsAcceptanceFact(Id)]
    public void AnInfiniteAimOrPointIsRefusedWithAReasonAndTheConnectionStays()
    {
        Assert.True(Fault(false, "Skill rejected: invalid aim direction.", 0, 0) == null, $"{Id}: the measure refuses a good refusal");
        Assert.True(Fault(true, "", 0, 0) != null && Fault(false, "", 0, 0) != null
                && Fault(false, CastChecks.Say(CastRefusal.UnknownSkill), 0, 0) != null && Fault(false, "no", 1, 0) != null
                && Fault(false, "no", 0, 15) != null,
            $"{Id}: the measure takes a bad answer");

        Arena.Run(Id, arena =>
        {
            Fighter caster = arena.Join("breaker", Casting.Start);
            arena.Enemy(Casting.Ahead(Casting.Start, 2f));
            List<string> failed = [];
            foreach (string skill in Casting.Eight)
            {
                foreach (string number in new[] { "1e39", "-1e39" })
                {
                    caster.Refresh();
                    int mana = caster.Combatant.CurrentMana;
                    int hits = arena.Hits.Count;
                    bool written = false;
                    Answer answer = Casting.SendPayload(arena, caster, skill, Request(skill), raw: json =>
                    {
                        written = json.Contains("7777", StringComparison.Ordinal);
                        return json.Replace("7777", number);
                    });
                    int spent = mana - caster.Combatant.CurrentMana;
                    Casting.Finish(arena, skill, answer);
                    if (!written)
                    {
                        failed.Add($"{skill}: the request has no place for a target point");
                        break;
                    }

                    if (Fault(answer.Accepted, answer.Reason, arena.Hits.Count - hits, spent) is { } fault)
                    {
                        failed.Add($"{skill} with {number}: {(answer.Raw == null ? "no answer" : fault)}");
                    }
                }
            }

            caster.Refresh();
            if (caster.Cast("skill.bolt").Raw == null)
            {
                failed.Add("the connection did not stay: a Bolt afterwards got no answer");
            }

            Assert.True(failed.Count == 0, $"{Id}: {string.Join("; ", failed)}");
        });
    }

    // "NaN" is no number in JSON: the server may answer with a refusal or drop whoever sends it, and nothing happens.
    [NewSkillsAcceptanceFact(Id)]
    public void AnAimOrPointThatIsNotANumberHasNoEffect()
    {
        List<string> failed = [];
        foreach (string skill in Casting.Eight)
        {
            Arena.Run(Id, arena =>
            {
                Fighter caster = arena.Join("breaker", Casting.Start);
                arena.Enemy(Casting.Ahead(Casting.Start, 2f));
                bool written = false;
                ulong sent = caster.Wire.SentActionSequence;
                caster.SendChanged(Request(skill), json =>
                {
                    written = json.Contains("7777", StringComparison.Ordinal);
                    return json.Replace("7777", "\"NaN\"");
                });

                // A dropped connection must not be waited for, so the server is ticked without the arena.
                arena.Late.Set(caster.Wire, "_actionSequence", sent);
                // Until the server has answered or dropped the sender, and then a little longer.
                int after = 0;
                for (int tick = 0; tick < 100 && after < 8; tick++)
                {
                    after += arena.Server.Service.ConnectionCount == 0
                        || caster.Wire.Frames.Any(f => f.Decoded.Message is ServerActionMessage m && m.Result.ActionSequence > sent) ? 1 : 0;
                    arena.Server.Service.AdvanceOnceAsync(Dream.Simulation.Runtime.SimulationClock.FixedDeltaSeconds).GetAwaiter().GetResult();
                    Thread.Sleep(2);
                }

                bool accepted = caster.Wire.Frames.Select(f => f.Decoded.Message).OfType<ServerActionMessage>()
                    .Any(m => m.Result.ActionSequence > sent && m.Result.Accepted);
                if (!written)
                {
                    failed.Add($"{skill}: the request has no place for a target point");
                }
                else if (accepted || arena.Hits.Count > 0)
                {
                    failed.Add($"{skill} with NaN: accepted {accepted}, {arena.Hits.Count} hits");
                }
            });
        }

        Assert.True(failed.Count == 0, $"{Id}: {string.Join("; ", failed)}");
    }

    private static IPlayerActionPayload Request(string skill) => Casting.NeedsTarget(skill)
        ? Fighter.Request(Id, skill, Vector3.UnitZ, new Vector3(Mark, 1f, 48f))
        : Fighter.Request(Id, skill, new Vector3(Mark, 0f, 1f));

    // One point of mana may come back on the way (own reading).
    private static string? Fault(bool accepted, string reason, int hits, int manaSpent) =>
        accepted || hits > 0 || manaSpent > 1 ? $"accepted {accepted}, {hits} hits, {manaSpent} mana"
        : reason.Length == 0 || reason == CastChecks.Say(CastRefusal.UnknownSkill) ? $"no reason about the number: '{reason}'"
        : null;
}
