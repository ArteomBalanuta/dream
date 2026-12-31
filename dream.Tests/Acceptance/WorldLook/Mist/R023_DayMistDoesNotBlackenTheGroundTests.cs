using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Mist;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R023_DayMistDoesNotBlackenTheGroundTests
{
    // Bar: the requirements' table, "nowhere darkens the ground by more than a quarter".
    private const float Kept = 0.75f;

    // This test's reading: a block darker than this without the mist has nothing left to blacken.
    private const float Lit = 0.05f;

    [WorldLookFact("R023")]
    public void By_Day_The_War_Mist_Does_Not_Blacken_The_Ground()
    {
        Shot plain = Made(0.4f, 0.4f);
        Assert.True(Darkest(Made(0.35f, 0.4f), plain).Ratio >= Kept, "R023: the measure refuses a thin mist");
        Assert.False(Darkest(Made(0.4f, 0.2f), plain).Ratio >= Kept, "R023: the measure accepts one blackened corner");

        (Shot with, Shot without) = MistLooks.NoonMist("R023");
        (float ratio, int x, int y, int blocks) = Darkest(with, without);

        Assert.True(blocks > 100, $"R023: looked for lit ground to compare; measured only {blocks} lit blocks");
        Assert.True(ratio >= Kept,
            $"R023: looked for ground the noon war mist darkens by at most a quarter; measured {ratio:P0} of the " +
            $"brightness left in the 16x16 block at {x},{y}");
    }

    // The 16x16 block that keeps the least of its brightness.
    private static (float Ratio, int X, int Y, int Blocks) Darkest(Shot with, Shot without)
    {
        (float Ratio, int X, int Y) darkest = (float.MaxValue, 0, 0);
        int blocks = 0;
        for (int y = 0; y + 16 <= with.Height; y += 16)
        {
            for (int x = 0; x + 16 <= with.Width; x += 16)
            {
                float before = Shot.Luma(without.Mean(x, y, 16, 16));
                if (before < Lit)
                {
                    continue;
                }

                blocks++;
                float ratio = Shot.Luma(with.Mean(x, y, 16, 16)) / before;
                if (ratio < darkest.Ratio)
                {
                    darkest = (ratio, x, y);
                }
            }
        }

        return (darkest.Ratio, darkest.X, darkest.Y, blocks);
    }

    // A flat picture whose lower right quarter has a value of its own.
    private static Shot Made(float rest, float corner)
    {
        float[] rgb = new float[64 * 64 * 3];
        for (int i = 0; i < 64 * 64; i++)
        {
            Array.Fill(rgb, i % 64 >= 32 && i / 64 < 32 ? corner : rest, i * 3, 3);
        }

        return new Shot(64, 64, rgb);
    }
}
