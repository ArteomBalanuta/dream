using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Lock;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

// R055: a cast ends when the caster dies.
public sealed class R055_DeathEndsTheCastTests
{
    private const string Id = "R055";

    [NewSkillsAcceptanceFact(Id)]
    public void NoHitFallsAfterTheCasterDies()
    {
        Measures.Proves(Id, Measures.HitsAfterCut([10, 30], [10], 20), Measures.HitsAfterCut([10, 30], [10, 30], 20));

        Arena.Run(Id, arena =>
        {
            List<string> wrong = Casts.CutWhirlwind(arena, Cut.Death);
            Assert.True(wrong.Count == 0, $"{Id}: {string.Join("; ", wrong)}");
        });
    }
}
