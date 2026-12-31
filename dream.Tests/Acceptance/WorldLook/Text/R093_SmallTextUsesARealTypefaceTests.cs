using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Text;

[Collection(nameof(RenderThreadAffinityCollection))]
public sealed class R093_SmallTextUsesARealTypefaceTests
{
    [WorldLookFact("R093")]
    public void The_Hud_Draws_Its_Letters_With_Cinzel_Or_Eb_Garamond()
    {
        string? fault = Faces.Fault(Faces.OnScreen("R093"));
        Assert.True(fault == null, $"R093: {fault}");
    }

    [WorldLookFact("R093")]
    public void The_Measure_Takes_The_Two_Files_And_Refuses_The_Pixel_Face()
    {
        foreach (float pixels in new[] { 11f, 13f, 16f, 24f, 38f })
        {
            Assert.Null(Faces.Fault(Faces.Sample(Faces.Cinzel, pixels)));
            Assert.Null(Faces.Fault(Faces.Sample(Faces.Garamond, pixels)));
        }

        Assert.NotNull(Faces.Fault(Faces.Sample(Faces.Pixel, 13f)));
        Assert.NotNull(Faces.Fault([.. Faces.Sample(Faces.Garamond, 24f), .. Faces.Sample(Faces.Garamond, 16f), .. Faces.Sample(Faces.Pixel, 13f).Take(1)]));
        Assert.NotNull(Faces.Fault([]));
    }
}
