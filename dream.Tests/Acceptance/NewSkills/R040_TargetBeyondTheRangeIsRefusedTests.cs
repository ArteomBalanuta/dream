using Dream.Simulation.Enemies;
using Dream.Simulation.SkillContracts;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Authority;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

// R040: the server checks that a target point is in the range of the skill, and nothing takes effect beyond it.
public sealed class R040_TargetBeyondTheRangeIsRefusedTests
{
    private const string Id = "R040";

    [NewSkillsAcceptanceFact(Id)]
    public void APointBeyondTheRangeIsRefusedWithAReasonAndOneWithinIsTaken()
    {
        // D-08: the server allows 0.25 m.
        Assert.True(Faults(new Seen(false, "Skill rejected: that place is out of range.", 0, 0, false), inRange: false) == null, $"{Id}: the measure refuses a good refusal");
        Assert.True(Faults(new Seen(true, "", 0, 15, true), inRange: true) == null, $"{Id}: the measure refuses a good cast");
        foreach (Seen bad in new[]
        {
            new Seen(true, "", 1, 15, true), new Seen(false, "", 0, 0, false), new Seen(false, "Skill rejected: unknown skill.", 0, 0, false),
            new Seen(false, "no", 0, 15, false)
        })
        {
            Assert.True(Faults(bad, inRange: false) != null, $"{Id}: the measure takes {bad} beyond the range");
        }

        Arena.Run(Id, arena =>
        {
            Fighter caster = arena.Join("reacher", Casting.Start);
            EnemyActor enemy = arena.Enemy(Casting.Ahead(Casting.Start, -12f));
            List<string> failed = [];
            foreach (string skill in Casting.Eight.Where(Casting.NeedsTarget))
            {
                float range = Casting.Row(skill).Range;

                // Towards -Z: the map goes on far enough there.
                foreach ((float distance, bool inRange) in new[] { (range + 0.2f, true), (range + 1f, false), (60f, false) })
                {
                    caster.Place(Casting.Start);
                    caster.Refresh();
                    Vector3 point = Casting.Ahead(Casting.Start, -distance);

                    // Where the cast is to be taken, nobody may stand in the way of the landing.
                    arena.Hold(enemy, inRange ? Casting.Ahead(Casting.Start, 6f) : point);
                    arena.Step(2);
                    int hits = arena.HitsOn(enemy).Count();
                    int mana = caster.Combatant.CurrentMana;
                    Answer answer = caster.Cast(skill, target: point);
                    int spent = mana - caster.Combatant.CurrentMana;
                    bool cooling = !caster.IsReady(skill);
                    Casting.Finish(arena, skill, answer);

                    Seen seen = new(answer.Accepted, answer.Raw == null ? "" : answer.Reason,
                        inRange ? 0 : arena.HitsOn(enemy).Count() - hits, spent, cooling);
                    if (Faults(seen, inRange) is { } fault)
                    {
                        failed.Add($"{skill} at {distance:0.0} m of {range:0} m: {fault}");
                    }
                }
            }

            Assert.True(failed.Count == 0, $"{Id}: {string.Join("; ", failed)}");
        });
    }

    private sealed record Seen(bool Accepted, string Reason, int HitsThere, int ManaSpent, bool Cooling);

    private static string? Faults(Seen seen, bool inRange)
    {
        if (inRange)
        {
            return seen.Accepted ? null : $"refused: {seen.Reason}";
        }

        if (seen.Accepted || seen.HitsThere > 0)
        {
            return $"accepted {seen.Accepted}, {seen.HitsThere} hits there";
        }

        if (seen.Reason.Length == 0 || seen.Reason == CastChecks.Say(CastRefusal.UnknownSkill))
        {
            return $"no reason about the point: '{seen.Reason}'";
        }

        // One point of mana may come back on the way (own reading).
        return seen.ManaSpent > 1 || seen.Cooling ? "a refused cast cost something" : null;
    }
}
