using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Fades;

[Collection(nameof(RenderThreadAffinityCollection))]
public sealed class R104_WindowsFadeTests
{
    [WorldLookFact("R104")]
    public void WindowsOpenAndCloseThroughPartOpacityAndTakeNoClickWhileClosing()
    {
        Assert.True(FadeMeasure.Problem(FadeMeasure.Ramp(true), true) == null, "R104: the measure refuses a good opening");
        Assert.True(FadeMeasure.Problem(FadeMeasure.Ramp(false), false) == null, "R104: the measure refuses a good closing");

        Assert.True(FadeMeasure.ReadsMadeUpPictures(0f, 0.25f, 0.5f, 1f), "R104: the measure misreads made-up pictures");

        FadeTakes takes = FadeTakes.Get;
        takes.Require("R104", "bag");
        string? opening = FadeMeasure.Problem(takes.BagOpening, opening: true);
        Assert.True(opening == null, $"R104: the opening bag: {opening}");
        string? closing = FadeMeasure.Problem(takes.BagClosing, opening: false);
        Assert.True(closing == null, $"R104: the closing bag: {closing}");
        takes.Require("R104", "click");
        Assert.True(takes.ClickOnClosing == null, $"R104: a click on the closing bag was taken: {takes.ClickOnClosing}");
    }
}
