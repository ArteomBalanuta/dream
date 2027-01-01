using Xunit;
using Xunit.Sdk;

namespace Dream.Tests.Acceptance.WorldLook;

public sealed class WorldLookFactAttributeTests
{
    [Fact]
    public void Only_1_Lets_The_Test_Run()
    {
        foreach (string? value in new[] { null, "", "0", "true", " 1", "1 " })
        {
            Assert.Contains("DREAM_ACCEPTANCE", WorldLookFactAttribute.SkipReason(value));
        }

        Assert.Null(WorldLookFactAttribute.SkipReason("1"));

        // The attribute applies that rule to the variable as this process has it, which is only read here.
        Assert.Equal(
            WorldLookFactAttribute.SkipReason(Environment.GetEnvironmentVariable("DREAM_ACCEPTANCE")),
            new WorldLookFactAttribute("R000").Skip);
    }

    [Fact]
    public void A_Marked_Method_Offers_Its_Id_As_A_Trait()
    {
        var marked = typeof(WorldLookFactAttributeTests).GetMethod(nameof(A_Marked_Test_Runs_Only_When_Asked))!;

        Assert.Equal([new KeyValuePair<string, string>("WorldLook", "R000")], TraitHelper.GetTraits(marked));
    }

    // R000 is no requirement, so a filter for a real one never selects this test.
    [WorldLookFact("R000")]
    public void A_Marked_Test_Runs_Only_When_Asked()
    {
        Assert.Equal("1", Environment.GetEnvironmentVariable("DREAM_ACCEPTANCE"));
    }
}
