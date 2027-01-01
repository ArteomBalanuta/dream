using OpenTK.Mathematics;

namespace Dream.Tests.Acceptance.WorldLook.Kick;

// How far one picture lies from another, in pixels, +X right and +Y down. The finished picture of a frame is held against
// the world before the last picture step of the same frame, so that nothing but a shift of that step can show: whatever
// else moves or lights up is in both. A brighter, darker or graded picture counts as no shift.
internal static class PictureShift
{
    private const int TileSize = 40;
    private const int Search = 5;
    private const int Refinements = 4;

    // A refinement this small changes nothing that the rules could see.
    private const float Settled = 0.02f;

    // A tile with less than this spread of brightness (0..1) shows nothing that could be seen to move.
    private const double FlatSpread = 0.004;

    // Six tiles about the middle of the picture, clear of the bars at its edges. They lie evenly about the centre, so
    // that the enlargement which hides the edges of a shifted picture cancels out of the middle value.
    public static (int X, int Y)[] MiddleTiles(int width, int height) =>
    [
        .. from fy in new[] { 0.35f, 0.65f }
           from fx in new[] { 0.25f, 0.5f, 0.75f }
           select ((int)(fx * width) - (TileSize / 2), (int)(fy * height) - (TileSize / 2))
    ];

    // Tiles side by side over one rectangle.
    public static (int X, int Y)[] TilesOver(int left, int top, int right, int bottom, int width, int height)
    {
        List<(int, int)> tiles = [];
        // Inside the margin the measure needs from the picture's edge, or it would skip the tile.
        int y = Math.Min(Math.Max(top, bottom - TileSize), height - TileSize - Search - 2);
        for (int x = Math.Max(left, Search + 2); x + TileSize <= Math.Min(right, width - Search - 2); x += TileSize)
        {
            tiles.Add((x, y));
        }

        return [.. tiles];
    }

    // The brightness of a picture in and around the tiles; the rest, which the measure never reads, stays 0.
    public static float[] Luma(Shot shot, (int X, int Y)[] tiles)
    {
        const int Around = 2 * Search;
        float[] luma = new float[shot.Width * shot.Height];
        foreach ((int left, int top) in tiles)
        {
            for (int y = Math.Max(top - Around, 0); y < Math.Min(top + TileSize + Around, shot.Height); y++)
            {
                for (int x = Math.Max(left - Around, 0); x < Math.Min(left + TileSize + Around, shot.Width); x++)
                {
                    luma[(y * shot.Width) + x] = Math.Clamp(Shot.Luma(shot[x, y]), 0f, 1f);
                }
            }
        }

        return luma;
    }

    // The middle value of the tiles' shifts; null when no tile has anything to look at.
    public static Vector2? Between(float[] from, float[] to, int width, int height, (int X, int Y)[] tiles)
    {
        List<float> xs = [];
        List<float> ys = [];
        foreach ((int x, int y) in tiles)
        {
            if (x < Search + 2 || y < Search + 2 || x + TileSize > width - Search - 2 || y + TileSize > height - Search - 2)
            {
                continue;
            }

            if (OfTile(from, to, width, x, y) is { } shift)
            {
                xs.Add(shift.X);
                ys.Add(shift.Y);
            }
        }

        return xs.Count == 0 ? null : new Vector2(Middle(xs), Middle(ys));
    }

    private static float Middle(List<float> values)
    {
        values.Sort();
        return (values[(values.Count - 1) / 2] + values[values.Count / 2]) * 0.5f;
    }

    // to(p) = gain * from(p - d) + offset. A search over whole pixels, then refined to parts of a pixel.
    private static Vector2? OfTile(float[] from, float[] to, int width, int left, int top)
    {
        double sum = 0, squares = 0;
        for (int y = top; y < top + TileSize; y++)
        {
            for (int x = left; x < left + TileSize; x++)
            {
                double value = to[(y * width) + x];
                sum += value;
                squares += value * value;
            }
        }

        double count = TileSize * TileSize;
        if (Math.Sqrt(Math.Max((squares / count) - (sum / count * (sum / count)), 0)) < FlatSpread)
        {
            return null;
        }

        double best = double.MaxValue;
        Vector2 d = Vector2.Zero;
        for (int dy = -Search; dy <= Search; dy++)
        {
            for (int dx = -Search; dx <= Search; dx++)
            {
                double s = 0, ss = 0;
                int n = 0;
                for (int y = top; y < top + TileSize; y += 3)
                {
                    for (int x = left; x < left + TileSize; x += 3)
                    {
                        double difference = to[(y * width) + x] - from[((y - dy) * width) + x - dx];
                        s += difference;
                        ss += difference * difference;
                        n++;
                    }
                }

                double spread = (ss / n) - (s / n * (s / n));
                if (spread < best)
                {
                    (best, d) = (spread, new Vector2(dx, dy));
                }
            }
        }

        double[,] m = new double[4, 5];
        double[] row = new double[4];
        for (int pass = 0; pass < Refinements; pass++)
        {
            Array.Clear(m);
            for (int y = top; y < top + TileSize; y++)
            {
                for (int x = left; x < left + TileSize; x++)
                {
                    float px = x - d.X, py = y - d.Y;
                    row[0] = Sample(from, width, px, py);
                    row[1] = 1;
                    row[2] = (Sample(from, width, px + 1, py) - Sample(from, width, px - 1, py)) * 0.5;
                    row[3] = (Sample(from, width, px, py + 1) - Sample(from, width, px, py - 1)) * 0.5;
                    double target = to[(y * width) + x];
                    for (int i = 0; i < 4; i++)
                    {
                        for (int j = 0; j < 4; j++)
                        {
                            m[i, j] += row[i] * row[j];
                        }

                        m[i, 4] += row[i] * target;
                    }
                }
            }

            if (!Solve(m, out double[] c) || c[0] <= 0.05)
            {
                return null;
            }

            Vector2 step = new((float)(-c[2] / c[0]), (float)(-c[3] / c[0]));
            if (step.Length > 1f)
            {
                step.Normalize();
            }

            d += step;
            if (step.Length < Settled)
            {
                break;
            }
        }

        return d;
    }

    private static float Sample(float[] picture, int width, float x, float y)
    {
        int height = picture.Length / width;
        x = Math.Clamp(x, 0f, width - 1.001f);
        y = Math.Clamp(y, 0f, height - 1.001f);
        int ix = (int)x, iy = (int)y;
        float fx = x - ix, fy = y - iy;
        int i = (iy * width) + ix;
        float upper = picture[i] + ((picture[i + 1] - picture[i]) * fx);
        float lower = picture[i + width] + ((picture[i + width + 1] - picture[i + width]) * fx);
        return upper + ((lower - upper) * fy);
    }

    private static bool Solve(double[,] m, out double[] solution)
    {
        solution = new double[4];
        for (int column = 0; column < 4; column++)
        {
            int pivot = column;
            for (int r = column + 1; r < 4; r++)
            {
                pivot = Math.Abs(m[r, column]) > Math.Abs(m[pivot, column]) ? r : pivot;
            }

            if (Math.Abs(m[pivot, column]) < 1e-9)
            {
                return false;
            }

            for (int j = 0; j < 5; j++)
            {
                (m[column, j], m[pivot, j]) = (m[pivot, j], m[column, j]);
            }

            for (int r = 0; r < 4; r++)
            {
                if (r != column)
                {
                    double factor = m[r, column] / m[column, column];
                    for (int j = column; j < 5; j++)
                    {
                        m[r, j] -= factor * m[column, j];
                    }
                }
            }
        }

        for (int i = 0; i < 4; i++)
        {
            solution[i] = m[i, 4] / m[i, i];
        }

        return true;
    }
}
