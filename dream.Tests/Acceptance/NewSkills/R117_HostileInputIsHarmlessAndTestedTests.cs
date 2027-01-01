using System.Diagnostics;
using System.Text.Json.Nodes;
using Dream.Multiplayer.Protocol;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Authority;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

// R117: tests in the way of the existing skill tests cover hostile input to the new skills.
public sealed class R117_HostileInputIsHarmlessAndTestedTests
{
    private const string Id = "R117";
    private const string Dash = "skill.dash-strike";

    [NewSkillsAcceptanceFact(Id)]
    public void TestsOutsideThisFolderSendHostileInputToTheEight()
    {
        string every = string.Join(' ', Casting.Eight.Select(key => $"\"{key}\""));
        Assert.True(HostileTestSearch.Missing([$"new SkillUseIntent(key, new(float.NaN, 0, 0)) {every}"], Casting.Eight).Count == 0,
            $"{Id}: the search misses a test of all eight");
        Assert.True(HostileTestSearch.Missing([$"new SkillUseIntent(key) {every}", $"float.NaN {every}"], Casting.Eight).Count == 8,
            $"{Id}: the search counts a file without a cast or without hostile input");

        List<string> missing = HostileTestSearch.Missing(HostileTestSearch.Sources(), Casting.Eight);
        Assert.True(missing.Count == 0, $"{Id}: no test outside the acceptance tests casts these with hostile input: {string.Join(", ", missing)}");
    }

    // Scenario 6 of the system: a changed client, and a stranger who must not notice.
    [NewSkillsAcceptanceFact(Id)]
    public void AChangedClientGainsNothingAndNobodyElseNotices()
    {
        Arena.Run(Id, arena =>
        {
            Fighter liar = arena.Join("liar", Casting.Start);
            Fighter stranger = arena.Join("stranger", Casting.Start + new Vector3(8f, 0f, 0f));
            Vector3 strangerAt = stranger.Position;
            int strangerHealth = stranger.Combatant.Health.CurrentHealth;
            List<string> failed = [];

            // A point that is not a number, one 60 m away and a skill that does not exist: nothing at all.
            Nothing(arena, liar, failed, "a point that is not finite", "skill.leap-slam", new Vector3(7777f, 1f, 44.5f),
                json => json.Replace("7777", "1e39"));
            Nothing(arena, liar, failed, "a point 60 m away", "skill.falling-star", Casting.Ahead(Casting.Start, -60f));
            Nothing(arena, liar, failed, "a skill that does not exist", "skill.no-such", null);

            // A command number far ahead, on the wire and in whatever numbers the request holds: at most one cast, paid for.
            liar.Refresh();
            arena.Late.Set(liar.Wire, "_actionSequence", liar.Wire.SentActionSequence + 1_000_000);
            int mana = liar.Combatant.CurrentMana;
            Answer ahead = Casting.SendPayload(arena, liar, Dash, Fighter.Request(Id, Dash, Vector3.UnitZ), request =>
            {
                foreach (string name in request.Where(p => p.Value is JsonValue v && v.TryGetValue(out long _)).Select(p => p.Key).ToList())
                {
                    request[name] = (long)request[name]! + 1_000_000;
                }
            });
            int cost = Casting.Row(Dash).ManaCost;
            if (mana - liar.Combatant.CurrentMana > (ahead.Accepted ? cost : 1))
            {
                failed.Add($"a command number far ahead: {mana - liar.Combatant.CurrentMana} mana");
            }

            Casting.Finish(arena, Dash, ahead);

            // What a step costs here while nobody floods, the wire included.
            List<double> calmMs = [];
            for (int tick = 0; tick < 64; tick++)
            {
                calmMs.Add(Timed(arena));
            }

            // A hundred dashes in one second.
            liar.Place(Casting.Start);
            liar.Refresh();
            arena.Step(2);
            Vector3 from = liar.Position;
            mana = liar.Combatant.CurrentMana;
            int lowest = mana;
            ulong first = liar.Wire.SentActionSequence + 1;
            List<double> tickMs = [];
            for (int tick = 0; tick < 64; tick++)
            {
                for (int i = 0; i < (tick < 36 ? 2 : 1); i++)
                {
                    liar.Wire.SendActionAsync(Fighter.Request(Id, Dash, Vector3.UnitZ)).GetAwaiter().GetResult();
                }

                tickMs.Add(Timed(arena));
                lowest = Math.Min(lowest, liar.Combatant.CurrentMana);
            }

            arena.Step(40);
            AuthoritativeActionResult[] answers = [.. liar.Received<ServerActionMessage>().Select(m => m.Result).Where(r => r.ActionSequence >= first)];
            int accepted = answers.Count(r => r.Accepted);
            float way = (liar.Position - from).Xz.Length;
            int allowed = 1 + (64 / Math.Max(1, Casting.Row(Dash).CooldownTicks));
            if (accepted < 1 || accepted > allowed)
            {
                failed.Add($"a hundred dashes in one second: {accepted} accepted, the cooldown allows {allowed} and one is asked for; first refusal: {answers.FirstOrDefault(r => !r.Accepted)?.Rejection?.Reason}");
            }

            // Half a metre for rounding and the step of landing (own reading).
            if (mana - lowest > allowed * cost || way > (allowed * Casting.Row(Dash).Range) + 0.5f)
            {
                failed.Add($"a hundred dashes in one second cost {mana - lowest} mana and moved {way:0.0} m");
            }

            // The tick keeps its time: the flood adds less than one tick of 64 a second to the middle step. Compared with
            // calm steps, so that a busy machine does not count.
            double calm = Middle(calmMs);
            double flooded = Middle(tickMs);
            if (flooded > calm + (1000d / 64d))
            {
                failed.Add($"a step took {flooded:0.0} ms under the flood and {calm:0.0} ms without it");
            }

            if (stranger.Combatant.Health.CurrentHealth < strangerHealth || (stranger.Position - strangerAt).Length > 0.1f
                || arena.HitsOn(stranger).Any())
            {
                failed.Add("the other player was hurt or moved");
            }

            stranger.Refresh();
            Answer own = stranger.Cast("skill.bolt");
            if (!own.Accepted)
            {
                failed.Add($"the other player could not cast afterwards: {own.Reason}");
            }

            Assert.True(failed.Count == 0, $"{Id}: {string.Join("; ", failed)}");
        });
    }

    private static double Timed(Arena arena)
    {
        long began = Stopwatch.GetTimestamp();
        arena.Step();
        return Stopwatch.GetElapsedTime(began).TotalMilliseconds;
    }

    private static double Middle(List<double> times) => times.Order().ElementAt(times.Count / 2);

    private static void Nothing(Arena arena, Fighter liar, List<string> failed, string what, string skill, Vector3? point,
        Func<string, string>? raw = null)
    {
        liar.Refresh();
        int mana = liar.Combatant.CurrentMana;
        int hits = arena.Hits.Count;
        Vector3 from = liar.Position;
        Answer answer = Casting.SendPayload(arena, liar, skill, Fighter.Request("R117", skill, point == null ? Vector3.UnitZ : null, point), raw: raw);
        arena.Step(answer.Accepted ? 80 : 4);
        if (answer.Accepted || arena.Hits.Count != hits || (liar.Position - from).Length > 0.1f || mana - liar.Combatant.CurrentMana > 1)
        {
            failed.Add($"{what}: accepted {answer.Accepted}, {arena.Hits.Count - hits} hits");
        }
    }
}
