using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Authority;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

// R036: the server decides the caster's position during a new skill.
public sealed class R036_ServerDecidesThePositionTests
{
    private const string Id = "R036";

    [NewSkillsAcceptanceFact(Id)]
    public void APlaceThatTheClientClaimsChangesNothing()
    {
        Outcome.CheckMeasure(Id);
        Arena.Run(Id, arena =>
        {
            const string Elsewhere = """{"x":10.5,"y":1.5,"z":10.5}""";
            List<string> failed = new Claims(arena).Compare(_ => Claims.Adding(
                ("position", Elsewhere), ("casterPosition", Elsewhere), ("origin", Elsewhere),
                ("landing", Elsewhere), ("endPosition", Elsewhere)));

            Assert.True(failed.Count == 0, $"{Id}: {string.Join("; ", failed)}");
        });
    }
}
