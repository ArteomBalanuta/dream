using Dream.Tests.Acceptance.NewSkills.Support.Seen;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R137_OthersSeeTheWarCryAuraTests
{
    [NewSkillsAcceptanceFact("R137")]
    public void AnOnlookerSeesAnAuraOnTheStrengthenedFigure()
    {
        AuraSeen other = SeenAura.Both("R137").Other;

        SeenAura.Assert("R137", "the other player's figure", other);
    }

    [NewSkillsAcceptanceFact("R137")]
    public void TheMeasureRefusesAnAuraThatStays()
    {
        Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => SeenAura.Assert("R137", "a figure", new AuraSeen { Walked = 2f, During = 800, Idle = 40, Left = 800 }));
    }
}
