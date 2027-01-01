using Dream.Tests.Acceptance.NewSkills.Support.Seen;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R010_EachSkillHasAnEffectTests
{
    [NewSkillsAcceptanceFact("R010")]
    public void EachOfTheEightShowsAnEffectToAnOnlookerTowardPlusX() => Check("+x");

    [NewSkillsAcceptanceFact("R010")]
    public void EachOfTheEightShowsAnEffectToAnOnlookerTowardMinusX() => Check("-x");

    [NewSkillsAcceptanceFact("R010")]
    public void EachOfTheEightShowsAnEffectToAnOnlookerTowardPlusZ() => Check("+z");

    [NewSkillsAcceptanceFact("R010")]
    public void EachOfTheEightShowsAnEffectToAnOnlookerTowardMinusZ() => Check("-z");

    [NewSkillsAcceptanceFact("R010")]
    public void TheMeasureRefusesNoiseAndAcceptsAnEffect()
    {
        Assert.False(SeenMeasures.Stands(changed: 60, noise: 30), "R010: idle noise counted as an effect");
        Assert.True(SeenMeasures.Stands(changed: 900, noise: 30), "R010: an effect did not count");
    }

    private static void Check(string toward)
    {
        IReadOnlyList<CastSeen> casts = SeenRun.Casts("R010", toward);

        SeenRun.AssertAccepted("R010", casts);
        string[] bare = [.. casts.Where(c => !c.Effect).Select(c => $"{c} ({c.Pixels} pixels changed beside the figures, noise {c.Noise})")];
        Assert.True(bare.Length == 0, $"R010: no effect was seen for {string.Join(", ", bare)}");
    }
}
