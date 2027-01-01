using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Mist;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R039_DarkAreasShowNoBandingTests
{
    // Bars: the requirements' table, "no flat band wider than a few pixels, on average over neighbours". This test's
    // reading: neighbours are the 64 rows of the ramp and 5 columns; flat is a change under 0.15 of an 8 bit step;
    // a few pixels are 8. The ramp rises 25 steps over 512 columns, so plain rounding gives bands of 20.
    private const int Neighbours = 5;
    private const float Flat = 0.15f / 255f;
    private const int FewPixels = 8;

    [WorldLookFact("R039")]
    public void A_Dark_Ramp_Has_No_Wide_Flat_Band_After_The_Last_Step()
    {
        float[] ramp = DarkRamp.Pixels();
        Random noise = new(39);
        float[] dithered = [.. ramp.Select(v => MathF.Floor((v * 255f) + noise.NextSingle()) / 255f)];
        float[] rounded = [.. ramp.Select(v => MathF.Round(v * 255f) / 255f)];
        Assert.True(Widest(DarkRamp.Columns(dithered)) <= FewPixels, "R039: the measure refuses a dithered ramp");
        Assert.False(Widest(DarkRamp.Columns(rounded)) <= FewPixels, "R039: the measure accepts a rounded ramp");

        float[] columns = DarkRamp.Columns(MistLooks.Finish("R039").DarkDrawn);
        Assert.True(columns[^1] - columns[0] > 10f / 255f,
            $"R039: looked for a dark ramp after the last step; measured only {(columns[^1] - columns[0]) * 255f:0.0} steps from end to end");

        int widest = Widest(columns);
        Assert.True(widest <= FewPixels,
            $"R039: looked for no flat band wider than {FewPixels} pixels in a dark ramp after the last step; measured {widest}");
    }

    // The longest run of columns whose values, each averaged with its neighbours, stay within Flat of one another.
    private static int Widest(float[] columns)
    {
        float[] smooth = [.. Enumerable.Range(0, columns.Length - Neighbours + 1).Select(x => columns.Skip(x).Take(Neighbours).Average())];
        int widest = 0;
        for (int from = 0; from < smooth.Length; from++)
        {
            float low = smooth[from], high = smooth[from];
            int to = from;
            while (to < smooth.Length && MathF.Max(high, smooth[to]) - MathF.Min(low, smooth[to]) < Flat)
            {
                (low, high) = (MathF.Min(low, smooth[to]), MathF.Max(high, smooth[to]));
                to++;
            }

            widest = Math.Max(widest, to - from);
        }

        return widest;
    }
}
