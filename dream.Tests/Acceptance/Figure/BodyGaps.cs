namespace Dream.Tests.Acceptance.Figure;

/// <summary>Holes that a dressed figure shows where the bare one is solid.</summary>
internal static class BodyGaps
{
    /// <summary>
    /// The number of 2 x 2 blocks of background in <paramref name="dressed"/> that lie inside the bare figure, at least
    /// one pixel from its outline. A gap 1 px wide holds no such block; a wider one does.
    /// </summary>
    public static int WiderThanOnePixel(bool[] bare, bool[] dressed, int width, int height)
    {
        bool[] hole = new bool[bare.Length];
        for (int y = 1; y < height - 1; y++)
        {
            for (int x = 1; x < width - 1; x++)
            {
                int at = (y * width) + x;
                hole[at] = !dressed[at] && Solid(bare, at, width);
            }
        }

        int blocks = 0;
        for (int at = 0; at + width + 1 < hole.Length; at++)
        {
            if (hole[at] && hole[at + 1] && hole[at + width] && hole[at + width + 1])
            {
                blocks++;
            }
        }

        return blocks;
    }

    private static bool Solid(bool[] mask, int at, int width)
    {
        for (int row = -width; row <= width; row += width)
        {
            if (!mask[at + row - 1] || !mask[at + row] || !mask[at + row + 1])
            {
                return false;
            }
        }

        return true;
    }
}
