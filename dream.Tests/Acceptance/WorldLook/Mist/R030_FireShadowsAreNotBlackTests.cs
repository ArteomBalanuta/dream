using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Mist;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R030_FireShadowsAreNotBlackTests
{
    // Bars: the requirements' table says "more than zero"; this test asks for 3 %, above what rounding could give and
    // well under the eighth the slice plans. A pixel counts where fire adds at least 0.03 of brightness.
    private const float SomeLight = 0.03f;
    private const float FireLit = 0.03f;

    [WorldLookFact("R030")]
    public void A_Surface_In_The_Shadow_Of_A_Fire_Keeps_Some_Of_Its_Light()
    {
        float[] none = [.. Enumerable.Repeat(0.1f, 1000)];
        float[] lit = [.. Enumerable.Repeat(0.5f, 1000)];
        Assert.True(Kept(lit, [.. Enumerable.Repeat(0.15f, 1000)], none).Median > SomeLight,
            "R030: the measure refuses a shadow that keeps an eighth");
        Assert.False(Kept(lit, none, none).Median > SomeLight, "R030: the measure accepts a black shadow");

        MistLooks.BrazierView view = MistLooks.Brazier("R030");
        float[] unshadowed = Luma(view.Lit), dark = Luma(view.None);
        int cast = Kept(unshadowed, Luma(view.Normal), dark).Pixels;
        Assert.True(cast >= 200, $"R030: looked for shadows cast by fire at midnight; measured {cast} pixels in one, of {view.Lights} lights");

        (float median, int pixels) = Kept(unshadowed, Luma(view.Shadowed), dark);
        Assert.True(pixels >= 500, $"R030: looked for surfaces a fire can shade; measured {pixels} pixels");
        Assert.True(median > SomeLight,
            $"R030: looked for more than {SomeLight:P0} of a fire's light left in its shadow; measured a median of " +
            $"{median:P1} over {pixels} shaded pixels");
    }

    // Of the pixels that fire lights and the shadow darkens by a tenth or more, the share of the fire's light they
    // keep (the median), and how many they are.
    private static (float Median, int Pixels) Kept(float[] lit, float[] shadowed, float[] none)
    {
        List<float> kept = [];
        for (int i = 0; i < lit.Length; i++)
        {
            float fire = lit[i] - none[i];
            if (fire >= FireLit && (shadowed[i] - none[i]) / fire < 0.9f)
            {
                kept.Add((shadowed[i] - none[i]) / fire);
            }
        }

        kept.Sort();
        return (kept.Count == 0 ? 0f : kept[kept.Count / 2], kept.Count);
    }

    private static float[] Luma(Shot shot)
    {
        float[] luma = new float[shot.Width * shot.Height];
        for (int i = 0; i < luma.Length; i++)
        {
            luma[i] = Shot.Luma(shot[i % shot.Width, i / shot.Width]);
        }

        return luma;
    }
}
