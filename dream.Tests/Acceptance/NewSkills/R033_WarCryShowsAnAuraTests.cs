using Dream.Tests.Acceptance.NewSkills.Support.Seen;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R033_WarCryShowsAnAuraTests
{
    [NewSkillsAcceptanceFact("R033")]
    public void TheCasterSeesAnAuraOnTheirFigureWhileStrengthened()
    {
        AuraSeen own = SeenAura.Both("R033").Own;

        SeenAura.Assert("R033", "the caster's own figure", own);
    }

    [NewSkillsAcceptanceFact("R033")]
    public void TheMeasureRefusesAFigureWithoutAnAura()
    {
        Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => SeenAura.Assert("R033", "a figure", new AuraSeen { Walked = 2f, During = 50, Idle = 40 }));
        SeenAura.Assert("R033", "a figure", new AuraSeen { Walked = 2f, During = 800, Idle = 40, Left = 30 });
    }
}
