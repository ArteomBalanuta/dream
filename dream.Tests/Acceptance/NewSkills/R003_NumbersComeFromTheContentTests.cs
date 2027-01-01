using System.Text.Json.Nodes;
using Dream.Simulation.Content;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Basics;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

// R003: cost, cooldown, damage and reach of the eight are what a changed copy of the content says.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R003_NumbersComeFromTheContentTests
{
    // Cost, cooldown and damage (War Cry: the damage of a Bolt after it), and whether the far enemy was hit.
    private sealed record Seen(int Cost, int Cooldown, int[] Damage, bool FarHit);

    [NewSkillsAcceptanceFact("R003")]
    public void TheServerFollowsAChangedCopyOfTheContent()
    {
        Seen good = new(8, 100, [150], true);
        Basic.None("R003: the measure refuses a good example", Differences("skill.example", good, good));

        Dictionary<string, float> farAt = [];
        Dictionary<string, bool> farHit = [];
        List<string> problems = [];
        ChangedContent.Run("R003", rows =>
        {
            foreach ((string key, _) in Basic.Eight)
            {
                Assert.True(rows.TryGetValue(key, out JsonObject? row), $"R003: the content has no row {key}");
                Add(row!, "manaCost", 3);
                Add(row!, "cooldownTicks", 64);
                if (row!.ContainsKey("strengthenPercent"))
                {
                    Add(row, "strengthenPercent", 35);
                    continue;
                }

                Add(row, "damagePercent", 50);
                string reach = row.ContainsKey("radius") ? "radius" : "range";
                float shipped = (float)row[reach]!;

                // A longer reach and an enemy that only it gets to. A dash cannot be made much longer in the same ticks, so
                // it is shortened, past an enemy that the shipped length gets to.
                bool shorter = (string)row["kind"]! == "DashStrike";
                row[reach] = shorter ? Math.Max(1f, shipped - 3f) : shipped + 3f;
                farAt[key] = shorter ? shipped - 0.5f : shipped + 1.75f;
                farHit[key] = !shorter;
            }
        }, () => Arena.Run("R003", arena =>
        {
            Fighter caster = arena.Join("r003", Basic.Origin);
            var enemy = arena.Enemy(Basic.Ground(-20f, 0f));
            foreach ((string key, _) in Basic.Eight)
            {
                SkillDefinition row = Basic.Row("R003", key);
                bool shout = row.Kind == SkillKind.Shout;
                arena.Hold(enemy, shout ? Basic.Ground(0f, 4f) : Basic.Near(row));
                caster.Place(Basic.Origin);
                Basic.AwayFromRegen(arena);
                caster.Refresh();
                caster.SteadyDamage();
                int mana = caster.Combatant.CurrentMana;
                arena.Hits.Clear();
                Answer answer = Basic.Cast(caster, row);
                if (!answer.Accepted)
                {
                    problems.Add($"{key} was not accepted: {Basic.Said(answer)}");
                    continue;
                }

                int cost = mana - caster.Combatant.CurrentMana;
                bool readyEarly = (bool)arena.Late.Call(caster.Seat.Cooldowns, "IsReady", key, answer.Start + (ulong)row.CooldownTicks - 1)!;
                bool readyThen = (bool)arena.Late.Call(caster.Seat.Cooldowns, "IsReady", key, answer.Start + (ulong)row.CooldownTicks)!;
                Basic.Finish(arena, row, answer.Start);
                if (shout)
                {
                    caster.Refresh();
                    arena.Hits.Clear();
                    Basic.Finish(arena, row, caster.MustCast("skill.bolt", Vector3.UnitZ));
                }

                int[] damage = [.. arena.HitsOn(enemy).Select(hit => hit.Amount).Distinct()];
                bool far = false;
                if (!shout)
                {
                    bool aimed = row.Kind is SkillKind.LeapStrike or SkillKind.FallingStar;
                    bool around = row.Kind is SkillKind.MeleeSpin or SkillKind.RingBurst;
                    arena.Hold(enemy, aimed ? Basic.Ground(farAt[key], Basic.PlaceAhead)
                        : around ? Basic.Ground(farAt[key], 0f) : Basic.Ground(0f, farAt[key]));
                    caster.Refresh();
                    arena.Hits.Clear();
                    Answer second = Basic.Cast(caster, row);
                    Assert.True(second.Accepted, $"R003: a second cast of {key} was not accepted: {Basic.Said(second)}");
                    Basic.Finish(arena, row, second.Start);
                    far = arena.HitsOn(enemy).Any();
                }

                // Bolt's 120 percent of 100, strengthened by the changed share.
                int hit = shout ? 120 * (100 + row.StrengthenPercent) / 100 : row.DamagePercent;
                Seen wanted = new(row.ManaCost, row.CooldownTicks, [hit], !shout && farHit[key]);
                Seen seen = new(cost, !readyEarly && readyThen ? row.CooldownTicks : -1, damage, far);
                problems.AddRange(Differences(key, wanted, seen));
            }
        }));

        Basic.None("R003", problems);
    }

    private static void Add(JsonObject row, string name, int more) => row[name] = (int)row[name]! + more;

    // Damage within 1 for rounding.
    private static List<string> Differences(string key, Seen wanted, Seen seen)
    {
        List<string> differences = [];
        if (seen.Cost != wanted.Cost)
        {
            differences.Add($"{key} took {seen.Cost} mana, the content says {wanted.Cost}");
        }

        if (seen.Cooldown != wanted.Cooldown)
        {
            differences.Add($"the cooldown of {key} is not the {wanted.Cooldown} ticks of the content");
        }

        if (seen.Damage.Length == 0 || seen.Damage.Any(amount => Math.Abs(amount - wanted.Damage[0]) > 1))
        {
            differences.Add($"{key} did [{string.Join(", ", seen.Damage)}] damage, the content makes it {wanted.Damage[0]}");
        }

        if (seen.FarHit != wanted.FarHit)
        {
            differences.Add($"{key} {(seen.FarHit ? "hit" : "missed")} the enemy that its changed reach {(wanted.FarHit ? "gets to" : "leaves out")}");
        }

        return differences;
    }
}
