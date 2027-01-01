using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Lock;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

// R057: a cast ends when the caster disconnects.
public sealed class R057_DisconnectingEndsTheCastTests
{
    private const string Id = "R057";

    [NewSkillsAcceptanceFact(Id)]
    public void NoHitFallsAfterTheCasterDisconnects()
    {
        Measures.Proves(Id, Measures.HitsAfterCut([10, 30], [10], 20), Measures.HitsAfterCut([10, 30], [10, 30], 20));

        Arena.Run(Id, arena =>
        {
            List<string> wrong = Casts.CutWhirlwind(arena, Cut.Disconnect);
            Assert.True(wrong.Count == 0, $"{Id}: {string.Join("; ", wrong)}");
        });
    }
}
