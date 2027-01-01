using System.Text.Json.Nodes;
using Dream.Simulation.Content;
using Dream.Simulation.SkillContracts;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Basics;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

// R043: each skill has its own marks in the content, and the server's hits follow them when they are moved.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R043_TimingIsGivenPerSkillTests
{
    [NewSkillsAcceptanceFact("R043")]
    public void TheHitsOfEachSkillFollowItsOwnMovedMarks()
    {
        Basic.None("R043: the measure refuses a good example", Outside("skill.example", [32, 40], 30, 44, []));
        Basic.None("R043: the measure refuses a good example", Outside("skill.example", [30, 50], 30, 50, [30, 50]));

        List<string> problems = [];
        ChangedContent.Run("R043", rows =>
        {
            int number = 0;
            foreach ((string key, _) in Basic.Eight)
            {
                Assert.True(rows.TryGetValue(key, out JsonObject? row), $"R043: the content has no row {key}");
                Assert.True(row!["marks"] is JsonArray, $"R043: the content gives {key} no marks");

                // Each skill by a share of its own, so that one timing for all cannot pass.
                int later = 20 + (2 * number++);
                foreach (JsonNode? mark in (JsonArray)row["marks"]!)
                {
                    mark!["at"] = (int)mark["at"]! + later;
                }

                if (row["lockTicks"] is { } locked && (int)locked > 0)
                {
                    row["lockTicks"] = (int)locked + later;
                }
            }
        }, () => Arena.Run("R043", arena =>
        {
            Fighter caster = arena.Join("r043", Basic.Origin);
            var enemy = arena.Enemy(Basic.Ground(-20f, 0f));
            int number = 0;
            foreach ((string key, _) in Basic.Eight)
            {
                int later = 20 + (2 * number++);
                SkillDefinition row = Basic.Row("R043", key);
                bool shout = row.Kind == SkillKind.Shout;
                arena.Hold(enemy, shout ? Basic.Ground(0f, 4f) : Basic.Near(row));
                caster.Place(Basic.Origin);
                caster.Refresh();
                caster.SteadyDamage();
                arena.Hits.Clear();
                Answer answer = Basic.Cast(caster, row);
                if (!answer.Accepted)
                {
                    problems.Add($"{key} was not accepted: {Basic.Said(answer)}");
                    continue;
                }

                if (shout)
                {
                    problems.AddRange(Shout(arena, caster, enemy.Combatant.Actor.Id, row, answer.Start, later));
                    continue;
                }

                Basic.Finish(arena, row, answer.Start);
                int[] ticks = [.. arena.HitsOn(enemy).Select(hit => (int)((long)hit.Tick - (long)answer.Start))];
                (int first, int last, int[] exact) = Allowed(row);
                problems.AddRange(Outside(key, ticks, first, last, exact));
            }
        }));

        Basic.None("R043", problems);
    }

    // The ticks a hit of the skill may fall on: from first to last, and only those of exact if it names any.
    private static (int First, int Last, int[] Exact) Allowed(SkillDefinition row)
    {
        SkillTiming timing = row.Timing;
        int Of(SkillMarkKind kind) => timing.TickOf(kind);
        int[] At(params int[] ticks) => ticks;
        switch (row.Kind)
        {
            case SkillKind.MeleeSpin:
                int[] strikes = [.. timing.Marks.ToArray().Where(m => m.Kind == SkillMarkKind.Strike).Select(m => m.Tick)];
                return (strikes[0], strikes[^1], strikes);
            case SkillKind.LeapStrike:
                return (Of(SkillMarkKind.Arrive), Of(SkillMarkKind.Arrive), At(Of(SkillMarkKind.Arrive)));
            case SkillKind.FallingStar:
                return (Of(SkillMarkKind.Impact), Of(SkillMarkKind.Impact), At(Of(SkillMarkKind.Impact)));
            case SkillKind.GroundWave:
                return (Of(SkillMarkKind.Strike), Of(SkillMarkKind.WaveEnd), []);
            case SkillKind.DashStrike:
                return (Of(SkillMarkKind.Depart), Of(SkillMarkKind.Arrive), []);
            case SkillKind.BoltFan:
                return (Of(SkillMarkKind.Release), Of(SkillMarkKind.Release) + row.FlightTicks, []);
            default:
                return (Of(SkillMarkKind.Strike), Of(SkillMarkKind.RingFull), []);
        }
    }

    // ticks: of the hits, after the start. Every tick of exact must have a hit.
    private static List<string> Outside(string key, int[] ticks, int first, int last, int[] exact)
    {
        bool follows = ticks.Length > 0
            && ticks.All(tick => tick >= first && tick <= last && (exact.Length == 0 || exact.Contains(tick)))
            && exact.All(ticks.Contains);
        string wanted = exact.Length > 0 ? $"on [{string.Join(", ", exact)}]" : $"from {first} to {last}";
        return follows ? [] : [$"the hits of {key} fell on [{string.Join(", ", ticks)}] after the start, the moved marks say {wanted}"];
    }

    // War Cry hits nobody: its moved strike shows in the lock, which lasts until it (D-20), and in the strengthening.
    private static List<string> Shout(Arena arena, Fighter caster, int enemy, SkillDefinition row, ulong start, int later)
    {
        List<string> problems = [];
        int strike = row.Timing.TickOf(SkillMarkKind.Strike);
        while (arena.Tick < start + (ulong)(strike - (later / 2)))
        {
            arena.Step();
        }

        Answer early = caster.Cast("skill.bolt", Vector3.UnitZ);
        if (early.Accepted || early.Reason != CastChecks.Say(CastRefusal.StillCasting))
        {
            problems.Add($"a Bolt before the moved strike of {row.Key} was not refused as still casting: {Basic.Said(early)}");
        }

        Basic.Finish(arena, row, start);
        caster.Refresh();
        arena.Hits.Clear();
        ulong bolt = caster.MustCast("skill.bolt", Vector3.UnitZ);
        arena.Step(4);

        // Bolt's 120 percent of 100, strengthened, within 1 for rounding.
        int wanted = 120 * (100 + row.StrengthenPercent) / 100;
        int[] damage = [.. arena.Hits.Where(hit => hit.TargetId == enemy && hit.Tick >= bolt).Select(hit => hit.Amount)];
        if (damage.Length != 1 || Math.Abs(damage[0] - wanted) > 1)
        {
            problems.Add($"a Bolt after {row.Key} did [{string.Join(", ", damage)}] damage instead of {wanted}");
        }

        return problems;
    }
}
