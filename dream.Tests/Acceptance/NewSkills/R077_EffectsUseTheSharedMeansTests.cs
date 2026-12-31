using Dream.Tests.Acceptance.NewSkills.Support.Ground;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R077_EffectsUseTheSharedMeansTests
{
    [NewSkillsAcceptanceFact("R077")]
    public void TheEffectsAreDrawnByTheMeansThatAreThere()
    {
        Assert.True(Means.Judges(), "R077: the measure does not tell an own renderer from a use of the shared means");
        Looks.AssertSeen("R077", Looks.Day("R077").Casts);
        string[] own = [.. OwnWork.SourceFiles("R077").SelectMany(file => Means.OwnMeans(file.Path, file.Text))];
        Assert.True(own.Length == 0, $"R077: looked for drawing means of this system's own, found: {string.Join("; ", own)}");
    }
}
