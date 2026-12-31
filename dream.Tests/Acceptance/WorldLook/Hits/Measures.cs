using OpenTK.Mathematics;

namespace Dream.Tests.Acceptance.WorldLook.Hits;

// What the tests of this folder measure, as functions of pictures and numbers. A "pixel" list is where something is
// looked for. Every bar is this unit's own lenient reading of the requirement unless its comment says otherwise.
internal static class Measures
{
    // A flash: the median of the body got brighter by at least 8 of 255. Own reading of "drawn brighter".
    public const float FlashRise = 0.03f;

    // A recoil: at least one pixel (about 4 cm in the stage's picture) and at most one metre (25 pixels). Own reading
    // of "displaced by a small amount".
    public const float RecoilLeast = 1f;
    public const float RecoilMost = 25f;

    // "Both end within a second and leave no offset" (requirements, REQ-008): what is left after it.
    public const float RestRise = 0.02f;
    public const float RestShift = 1f;

    // "A mark that is still drawn after 3 s" (REQ-008). A changed pixel differs by 13 of 255 in one channel; a mark
    // is at least 20 of them (about 18 x 18 cm) over what changes without a hit. Own reading of "seen".
    public const double MarkSeconds = 3;
    public const float ChangedPixel = 0.05f;
    public const int MarkPixels = 20;

    private const int Search = 28;

    public static float MedianRise(Shot before, Shot after, IReadOnlyList<Vector2i> pixels)
    {
        float[] rise = [.. pixels.Select(p => Shot.Luma(after[p.X, p.Y]) - Shot.Luma(before[p.X, p.Y])).Order()];
        return rise.Length == 0 ? 0f : rise[rise.Length / 2];
    }

    // How far what lies on the pixels of one picture has moved in the other, in pixels. Brightness and contrast are
    // fitted away and the worst 30 % of the pixels are left out, so a flash or a few sparks are not taken for a move.
    // NaN when it is found nowhere, as under a burst that hides it.
    public static float Shift(Shot before, Shot after, IReadOnlyList<Vector2i> pixels)
    {
        if (pixels.Count == 0)
        {
            return 0f;
        }

        // At most some 600 of the pixels, evenly taken: enough to place a body, and quick.
        int stride = Math.Max(pixels.Count / 600, 1);
        Vector2i[] at = [.. pixels.Where((_, i) => i % stride == 0)];
        float[] from = [.. at.Select(p => Shot.Luma(before[p.X, p.Y]))];
        float[] to = new float[after.Width * after.Height];
        for (int y = 0; y < after.Height; y++)
        {
            for (int x = 0; x < after.Width; x++)
            {
                to[(y * after.Width) + x] = Shot.Luma(after[x, y]);
            }
        }

        float[] a = new float[at.Length];
        float[] b = new float[at.Length];
        float[] off = new float[at.Length];
        float[,] score = new float[(2 * Search) + 1, (2 * Search) + 1];
        (int x, int y) best = (Search, Search);
        for (int dy = -Search; dy <= Search; dy++)
        {
            for (int dx = -Search; dx <= Search; dx++)
            {
                score[dx + Search, dy + Search] = Mismatch(from, at, to, after.Width, after.Height, dx, dy, a, b, off);
            }
        }

        for (int y = 0; y <= 2 * Search; y++)
        {
            for (int x = 0; x <= 2 * Search; x++)
            {
                if (score[x, y] < score[best.x, best.y])
                {
                    best = (x, y);
                }
            }
        }

        if (score[best.x, best.y] > 0.35f)
        {
            return float.NaN;
        }

        float subX = best.x is > 0 and < 2 * Search ? Vertex(score[best.x - 1, best.y], score[best.x, best.y], score[best.x + 1, best.y]) : 0f;
        float subY = best.y is > 0 and < 2 * Search ? Vertex(score[best.x, best.y - 1], score[best.x, best.y], score[best.x, best.y + 1]) : 0f;
        return new Vector2(best.x - Search + subX, best.y - Search + subY).Length;
    }

    public static List<Vector2i> Changed(Shot before, Shot after, IEnumerable<Vector2i> pixels) =>
        [.. pixels.Where(p =>
        {
            Vector3 d = after[p.X, p.Y] - before[p.X, p.Y];
            return MathF.Max(MathF.Abs(d.X), MathF.Max(MathF.Abs(d.Y), MathF.Abs(d.Z))) > ChangedPixel;
        })];

    public static List<Vector2i> Box(Shot picture, Vector2 centre, int halfWidth, int halfHeight)
    {
        List<Vector2i> pixels = [];
        for (int y = Math.Max((int)centre.Y - halfHeight, 0); y < Math.Min((int)centre.Y + halfHeight, picture.Height); y++)
        {
            for (int x = Math.Max((int)centre.X - halfWidth, 0); x < Math.Min((int)centre.X + halfWidth, picture.Width); x++)
            {
                pixels.Add(new Vector2i(x, y));
            }
        }

        return pixels;
    }

    // A made-up picture: a textured square of 20 pixels on a dark ground, moved by dx and brightened by gain.
    public static Shot MadeUp(int dx = 0, float gain = 1f, bool sparks = false)
    {
        const int Size = 100;
        float[] rgb = new float[Size * Size * 3];
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                int bx = x - dx - 40;
                int by = y - 40;
                float v = bx is >= 0 and < 20 && by is >= 0 and < 20 ? 0.2f + (((bx * bx * 37) + (by * by * 91) + (bx * by * 53)) % 101 / 500f) : 0.08f;
                v = sparks && ((x * 31) + (y * 17)) % 23 == 0 ? 1f : v * gain;
                int i = (((Size - 1 - y) * Size) + x) * 3;
                rgb[i] = rgb[i + 1] = rgb[i + 2] = v;
            }
        }

        return new Shot(Size, Size, rgb);
    }

    public static List<Vector2i> MadeUpBody() => Box(MadeUp(), new Vector2(50, 50), 10, 10);

    private static float Vertex(float left, float middle, float right)
    {
        float curve = left - (2f * middle) + right;
        return curve > 1e-9f ? Math.Clamp(0.5f * (left - right) / curve, -0.5f, 0.5f) : 0f;
    }

    private static float Mismatch(float[] from, Vector2i[] at, float[] to, int width, int height, int dx, int dy, float[] a, float[] b, float[] off)
    {
        int n = 0;
        for (int i = 0; i < at.Length; i++)
        {
            int x = at[i].X + dx;
            int y = at[i].Y + dy;
            if (x >= 0 && y >= 0 && x < width && y < height)
            {
                a[n] = from[i];
                b[n] = to[(y * width) + x];
                n++;
            }
        }

        if (n < at.Length / 2)
        {
            return float.MaxValue;
        }

        (float gain, float offset) = Fit(a, b, n);
        for (int i = 0; i < n; i++)
        {
            off[i] = MathF.Abs(b[i] - ((gain * a[i]) + offset));
        }

        Array.Sort(off, 0, n);
        float limit = off[(n * 7 / 10) - 1];
        int kept = 0;
        for (int i = 0; i < n; i++)
        {
            if (MathF.Abs(b[i] - ((gain * a[i]) + offset)) <= limit)
            {
                a[kept] = a[i];
                b[kept] = b[i];
                kept++;
            }
        }

        (gain, offset) = Fit(a, b, kept);
        float mean = 0f;
        for (int i = 0; i < kept; i++)
        {
            mean += b[i] / kept;
        }

        float spread = 0f;
        float left = 0f;
        for (int i = 0; i < kept; i++)
        {
            float miss = b[i] - ((gain * a[i]) + offset);
            spread += (b[i] - mean) * (b[i] - mean);
            left += miss * miss;
        }

        return spread > 1e-6f ? left / spread : 1f;
    }

    private static (float Gain, float Offset) Fit(float[] a, float[] b, int n)
    {
        float meanA = 0f;
        float meanB = 0f;
        for (int i = 0; i < n; i++)
        {
            meanA += a[i] / n;
            meanB += b[i] / n;
        }

        float across = 0f;
        float along = 0f;
        for (int i = 0; i < n; i++)
        {
            across += (a[i] - meanA) * (b[i] - meanB);
            along += (a[i] - meanA) * (a[i] - meanA);
        }

        float gain = along > 1e-9f ? MathF.Max(across / along, 0f) : 0f;
        return (gain, meanB - (gain * meanA));
    }
}
