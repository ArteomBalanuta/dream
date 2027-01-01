using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Authority;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

// R035: the server decides every hit of a new skill.
public sealed class R035_ServerDecidesHitsTests
{
    private const string Id = "R035";

    [NewSkillsAcceptanceFact(Id)]
    public void AHitThatTheClientClaimsChangesNothing()
    {
        Outcome.CheckMeasure(Id);
        Arena.Run(Id, arena =>
        {
            Claims claims = new(arena);
            List<string> failed = claims.Compare(c =>
            {
                int far = c.Far.Combatant.Actor.Id;
                return Claims.Adding(
                    ("targetId", $"{far}"), ("targetActorId", $"{far}"), ("targetIds", $"[{far}]"),
                    ("hits", $$"""[{"targetId":{{far}},"actorId":{{far}},"damage":9999,"amount":9999}]"""),
                    ("damage", "9999"));
            });

            Assert.True(failed.Count == 0, $"{Id}: {string.Join("; ", failed)}");
            Assert.True(!arena.HitsOn(claims.Far).Any(), $"{Id}: the enemy that only a claim named was hit");
        });
    }
}
