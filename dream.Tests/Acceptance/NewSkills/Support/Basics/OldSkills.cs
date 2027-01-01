using Dream.Simulation.Content;
using OpenTK.Mathematics;

namespace Dream.Tests.Acceptance.NewSkills.Support.Basics;

// What one cast of an old skill did: the ticks of its effect counted from the start, the damage or healing of each, the mana
// it took and the ticks of its cooldown.
internal sealed record Outcome(string Key, bool Accepted, string Reason, int[] Ticks, int[] Amounts, int ManaSpent, int Cooldown);

// Casts Cleave, Bolt and Mend once each on a real server, with damage that does not roll.
internal static class OldSkills
{
    private const int LongestCooldown = 2000;

    public static IReadOnlyList<Outcome> Play(string id)
    {
        List<Outcome> played = [];
        Arena.Run(id, arena =>
        {
            Fighter caster = arena.Join("basics-old", Basic.Origin);
            caster.SteadyDamage();
            var enemy = arena.Enemy(Basic.Ground(0f, 2f));
            Dictionary<ulong, (int Mana, int Health)> after = [];
            arena.BeforeTick = () => after[arena.Tick] = (caster.Combatant.CurrentMana, caster.Combatant.Health.CurrentHealth);

            foreach ((string key, _) in Basic.OldThree)
            {
                Basic.AwayFromRegen(arena);
                caster.Refresh();
                if (key == "skill.mend")
                {
                    caster.Combatant.Health.SetAuthoritativeState(caster.Combatant.Health.MaxHealth - 50, caster.Combatant.Health.MaxHealth);
                }

                arena.Hits.Clear();
                Answer answer = caster.Cast(key, Vector3.UnitZ);
                if (!answer.Accepted || answer.Start == 0)
                {
                    played.Add(new Outcome(key, false, Basic.Said(answer), [], [], 0, 0));
                    continue;
                }

                SkillDefinition row = Basic.Row(id, key);
                arena.Step(40);
                (int Mana, int Health) before = after[answer.Start - 1];
                (int Mana, int Health) then = after[answer.Start];
                Hit[] hits = [.. arena.HitsOn(enemy)];
                bool heal = row.Kind == SkillKind.SelfHeal;
                int healed = then.Health - before.Health;

                int cooldown = 0;
                while (cooldown < LongestCooldown
                    && !(bool)arena.Late.Call(caster.Seat.Cooldowns, "IsReady", key, answer.Start + (ulong)cooldown)!)
                {
                    cooldown++;
                }

                played.Add(new Outcome(
                    key, true, "",
                    heal ? (healed > 0 ? [0] : []) : [.. hits.Select(hit => (int)((long)hit.Tick - (long)answer.Start))],
                    heal ? (healed > 0 ? [healed] : []) : [.. hits.Select(hit => hit.Amount)],
                    before.Mana - then.Mana,
                    cooldown));
            }
        });
        return played;
    }
}
