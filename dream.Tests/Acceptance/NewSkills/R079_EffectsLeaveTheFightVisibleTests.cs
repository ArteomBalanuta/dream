using Dream.Tests.Acceptance.NewSkills.Support.Ground;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R079_EffectsLeaveTheFightVisibleTests
{
    [NewSkillsAcceptanceFact("R079")]
    public void MostOfThePictureAroundTheCastersStaysUncovered()
    {
        Assert.True(0.2f <= Measures.MaxCovered && 0.8f > Measures.MaxCovered, "R079: the bar does not part a clear picture from a covered one");

        Looks looks = Looks.Day("R079");
        Looks.AssertSeen("R079", looks.Casts);
        string[] covering = [.. Looks.Eight.Where(skill => looks.Casts[skill].Covered > Measures.MaxCovered)
            .Select(skill => $"{skill} covers {looks.Casts[skill].Covered:P0}")];
        Assert.True(covering.Length == 0, $"R079: within 6 m of the caster, {string.Join("; ", covering)}");
        Assert.True(looks.CrowdCasting == 25 && looks.CrowdDrawn > 0, $"R079: of 25 players casting, the server accepted {looks.CrowdCasting}");
        Assert.True(looks.CrowdCovered <= Measures.MaxCovered, $"R079: with 25 casting, {looks.CrowdCovered:P0} of the ground within 6 m is covered");
    }
}
