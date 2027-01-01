using System.Text.Json.Nodes;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Authority;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

// R037: the server decides the cost and the cooldown of a new skill.
public sealed class R037_ServerDecidesCostAndCooldownTests
{
    private const string Id = "R037";

    private static readonly Action<JsonObject> Free = Claims.Adding(
        ("manaCost", "0"), ("cost", "0"), ("mana", "9999"), ("cooldownTicks", "0"), ("cooldown", "0"));

    [NewSkillsAcceptanceFact(Id)]
    public void ACostAndACooldownThatTheClientClaimsChangeNothing()
    {
        Outcome.CheckMeasure(Id);
        Arena.Run(Id, arena =>
        {
            Claims claims = new(arena);
            List<string> failed = claims.Compare(_ => Free);
            foreach (string skill in Casting.Eight)
            {
                int cost = Casting.Row(skill).ManaCost;
                claims.Ready(skill);
                Outcome first = claims.Cast(skill);
                if (!first.Accepted)
                {
                    continue; // named above
                }

                // The content's cost; mana that comes back on the way is at most 2 (own reading).
                if (first.ManaSpent < cost - 2 || first.ManaSpent > cost)
                {
                    failed.Add($"{skill}: spent {first.ManaSpent} mana, its row says {cost}");
                }

                // Its lock is over and its cooldown is not.
                Outcome again = claims.Cast(skill, Free);
                if (again.Accepted || again.ManaSpent > 1)
                {
                    failed.Add($"{skill}: cast again during the cooldown with a claim: accepted {again.Accepted}, {again.ManaSpent} mana");
                }

                claims.Ready(skill);
                claims.Caster.Combatant.SetMana(cost - 3);
                Outcome poor = claims.Cast(skill, Free);
                if (poor.Accepted || poor.Hits.Length > 0 || poor.Cooldown > 0)
                {
                    failed.Add($"{skill}: with 3 mana too little and a claim: accepted {poor.Accepted}, hits [{poor.Hits}]");
                }
            }

            Assert.True(failed.Count == 0, $"{Id}: {string.Join("; ", failed)}");
        });
    }
}
