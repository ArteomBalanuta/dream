using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Lock;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

// R056: a cast ends when the caster leaves Combat mode.
public sealed class R056_LeavingCombatModeEndsTheCastTests
{
    private const string Id = "R056";

    [NewSkillsAcceptanceFact(Id)]
    public void NoHitFallsAfterTheCasterLeavesCombatMode()
    {
        Measures.Proves(Id, Measures.HitsAfterCut([10, 30], [10], 20), Measures.HitsAfterCut([10, 30], [10, 30], 20));

        Arena.Run(Id, arena =>
        {
            List<string> wrong = Casts.CutWhirlwind(arena, Cut.LeavingCombat);
            Assert.True(wrong.Count == 0, $"{Id}: {string.Join("; ", wrong)}");
        });
    }
}
