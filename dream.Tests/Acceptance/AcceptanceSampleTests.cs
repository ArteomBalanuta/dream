using Xunit;

namespace Dream.Tests.Acceptance;

/// <summary>
/// The sample of an acceptance test. <c>R000</c> is no requirement, so no real id ever looks proved by it.
/// </summary>
public sealed class AcceptanceSampleTests
{
    [AcceptanceFact("R000")]
    public void RunsOnlyWhenAskedFor() =>
        Assert.Equal("1", Environment.GetEnvironmentVariable("DREAM_ACCEPTANCE"));

    [AcceptanceTheory("R000")]
    [InlineData("R000", true)]
    [InlineData("R00", false)]
    public void TakesRows(string id, bool whole) => Assert.Equal(whole, id.Length == 4);
}
