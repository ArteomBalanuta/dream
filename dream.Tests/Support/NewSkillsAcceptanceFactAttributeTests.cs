using Dream.Tests.Acceptance.NewSkills;
using Xunit;
using Xunit.Sdk;

namespace Dream.Tests.Support;

public sealed class NewSkillsAcceptanceFactAttributeTests
{
    [Fact]
    public void Only_1_Lets_The_Test_Run()
    {
        foreach (string? value in new[] { null, "", "0", "true", " 1", "1 " })
        {
            Assert.Contains("DREAM_ACCEPTANCE", NewSkillsAcceptanceFactAttribute.SkipReason(value));
        }

        Assert.Null(NewSkillsAcceptanceFactAttribute.SkipReason("1"));

        // The attribute applies that rule to the variable as this process has it, which is only read here.
        var attribute = new NewSkillsAcceptanceFactAttribute("R000");
        Assert.Equal("R000", attribute.RequirementId);
        Assert.Equal(
            NewSkillsAcceptanceFactAttribute.SkipReason(Environment.GetEnvironmentVariable("DREAM_ACCEPTANCE")),
            attribute.Skip);
    }

    [Fact]
    public void A_Marked_Method_Offers_Its_Id_As_A_Trait()
    {
        var marked = typeof(NewSkillsAcceptanceFactAttributeTests).GetMethod(nameof(A_Marked_Test_Runs_Only_When_Asked))!;

        Assert.Equal([new KeyValuePair<string, string>("NewSkills", "R000")], TraitHelper.GetTraits(marked));
    }

    // R000 is no requirement, so a filter for a real one never selects this test.
    [NewSkillsAcceptanceFact("R000")]
    public void A_Marked_Test_Runs_Only_When_Asked()
    {
        Assert.Equal("1", Environment.GetEnvironmentVariable("DREAM_ACCEPTANCE"));
    }
}
