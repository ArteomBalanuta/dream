using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Fades;

[Collection(nameof(RenderThreadAffinityCollection))]
public sealed class R106_DeathScreenFadesTests
{
    [WorldLookFact("R106")]
    public void TheDeathScreenOpensAndClosesThroughPartOpacity()
    {
        Assert.True(FadeMeasure.Problem(FadeMeasure.Ramp(true), true) == null, "R106: the measure refuses a good opening");
        Assert.True(FadeMeasure.Problem(FadeMeasure.Ramp(false), false) == null, "R106: the measure refuses a good closing");

        Assert.True(FadeMeasure.ReadsMadeUpPictures(0f, 0.25f, 0.5f, 1f), "R106: the measure misreads made-up pictures");

        FadeTakes takes = FadeTakes.Get;
        takes.Require("R106", "death");
        string? opening = FadeMeasure.Problem(takes.DeathOpening, opening: true);
        Assert.True(opening == null, $"R106: the opening death screen: {opening}");
        string? closing = FadeMeasure.Problem(takes.DeathClosing, opening: false);
        Assert.True(closing == null, $"R106: the closing death screen: {closing}");
    }
}
