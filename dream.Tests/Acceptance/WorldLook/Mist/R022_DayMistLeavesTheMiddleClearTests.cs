using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Mist;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R022_DayMistLeavesTheMiddleClearTests
{
    // Bars: this test's reading of "nearly unchanged", lenient. Over the middle third of width and height the mist may
    // move a pixel's brightness by 0.01 of full scale on average (about 3 of 255) and no 16x16 block by more than 0.04.
    private const float MeanBar = 0.01f;
    private const float BlockBar = 0.04f;

    [WorldLookFact("R022")]
    public void By_Day_The_War_Mist_Leaves_The_Middle_Of_The_Screen_Clear()
    {
        Shot plain = Made(0.4f, 0.4f);
        Assert.True(Clear(Changes(Made(0.405f, 0.4f), plain)), "R022: the measure refuses a mist that can hardly be seen");
        Assert.False(Clear(Changes(Made(0.34f, 0.4f), plain)), "R022: the measure accepts a veil over the middle");

        (Shot with, Shot without) = MistLooks.NoonMist("R022");
        (float mean, float block) = Changes(with, without);

        Assert.True(Clear((mean, block)),
            $"R022: looked for a middle third the noon war mist leaves nearly unchanged (mean change at most {MeanBar}, " +
            $"16x16 blocks at most {BlockBar}); measured mean {mean:0.0000}, worst block {block:0.0000}");
    }

    private static bool Clear((float Mean, float Block) changes) => changes.Mean <= MeanBar && changes.Block <= BlockBar;

    // The mean change of brightness in the middle third, and that of its most changed block.
    private static (float Mean, float Block) Changes(Shot with, Shot without)
    {
        float sum = 0f, worst = 0f;
        int count = 0;
        for (int y = with.Height / 3; y + 16 <= 2 * with.Height / 3; y += 16)
        {
            for (int x = with.Width / 3; x + 16 <= 2 * with.Width / 3; x += 16)
            {
                float block = 0f;
                for (int row = y; row < y + 16; row++)
                {
                    for (int column = x; column < x + 16; column++)
                    {
                        block += MathF.Abs(Shot.Luma(with[column, row]) - Shot.Luma(without[column, row]));
                    }
                }

                block /= 256f;
                sum += block;
                worst = MathF.Max(worst, block);
                count++;
            }
        }

        Assert.True(count > 0, "R022: the middle third holds no block");
        return (sum / count, worst);
    }

    private static Shot Made(float middle, float rest)
    {
        float[] rgb = new float[96 * 96 * 3];
        for (int i = 0; i < 96 * 96; i++)
        {
            bool inside = i % 96 is >= 32 and < 64 && i / 96 is >= 32 and < 64;
            Array.Fill(rgb, inside ? middle : rest, i * 3, 3);
        }

        return new Shot(96, 96, rgb);
    }
}
