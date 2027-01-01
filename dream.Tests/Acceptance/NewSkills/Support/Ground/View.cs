using OpenTK.Mathematics;

namespace Dream.Tests.Acceptance.NewSkills.Support.Ground;

// The range every pixel moved in while nothing was cast, so that idle figures, dust and flames do not count as a change.
// It holds only the box around the fight, as the whole picture would take most of the run's time.
internal sealed class Envelope(int width, int height, Region box)
{
    private readonly int _left = box.Pixels.Min(p => p.X);
    private readonly int _right = box.Pixels.Max(p => p.X);
    private readonly int _top = box.Pixels.Min(p => p.Y);
    private readonly int _bottom = box.Pixels.Max(p => p.Y);
    private readonly Vector3[] _low = Enumerable.Repeat(new Vector3(float.MaxValue), width * height).ToArray();
    private readonly Vector3[] _high = Enumerable.Repeat(new Vector3(float.MinValue), width * height).ToArray();

    public void Add(Shot shot)
    {
        for (int y = _top; y <= _bottom; y++)
        {
            for (int x = _left; x <= _right; x++)
            {
                int i = (y * width) + x;
                Vector3 rgb = shot[x, y];
                _low[i] = Vector3.ComponentMin(_low[i], rgb);
                _high[i] = Vector3.ComponentMax(_high[i], rgb);
            }
        }
    }

    // How far outside the range the pixel is, on the channel that is farthest. Outside the box nothing was recorded.
    public float Outside(Shot shot, int x, int y)
    {
        if (x < _left || x > _right || y < _top || y > _bottom)
        {
            return 0f;
        }

        int i = (y * width) + x;
        Vector3 rgb = shot[x, y];
        Vector3 out_ = Vector3.ComponentMax(_low[i] - rgb, rgb - _high[i]);
        return MathF.Max(0f, MathF.Max(out_.X, MathF.Max(out_.Y, out_.Z)));
    }

    // The pixels that left the range by more than this, without the flecks that swaying grass and twigs make: a pixel counts
    // when at least five of the nine around and including it did.
    public bool[] Changed(Shot shot, float by)
    {
        bool[] outside = new bool[width * height];
        for (int y = _top; y <= _bottom; y++)
        {
            for (int x = _left; x <= _right; x++)
            {
                outside[(y * width) + x] = Outside(shot, x, y) > by;
            }
        }

        return Solid(outside, width, height);
    }

    public static bool[] Solid(bool[] outside, int width, int height)
    {
        bool[] solid = new bool[outside.Length];
        for (int y = 1; y < height - 1; y++)
        {
            for (int x = 1; x < width - 1; x++)
            {
                if (!outside[(y * width) + x])
                {
                    continue;
                }

                int around = 0;
                for (int row = y - 1; row <= y + 1; row++)
                {
                    for (int column = x - 1; column <= x + 1; column++)
                    {
                        around += outside[(row * width) + column] ? 1 : 0;
                    }
                }

                solid[(y * width) + x] = around >= 5;
            }
        }

        return solid;
    }

    // The brightest the pixel was while nothing was cast.
    public float HighLuma(int x, int y) => Shot.Luma(_high[(y * width) + x]);

    public float MiddleLuma(int x, int y)
    {
        int i = (y * width) + x;
        return Shot.Luma((_low[i] + _high[i]) * 0.5f);
    }
}

// A set of pixels of the picture.
internal sealed class Region(IReadOnlyList<(int X, int Y)> pixels)
{
    public IReadOnlyList<(int X, int Y)> Pixels { get; } = pixels;

    // The pixels of the ground (the plane at that height) within a radius of a place.
    public static Region Disc(Stage stage, Shot shot, Vector3 centre, float radius)
    {
        Vector2[] rim = [.. Enumerable.Range(0, 32).Select(i => Pixel(stage, shot, centre
            + new Vector3(MathF.Cos(i * MathF.Tau / 32f) * radius, 0f, MathF.Sin(i * MathF.Tau / 32f) * radius)))];
        return Inside(shot, rim.Min(p => p.X), rim.Min(p => p.Y), rim.Max(p => p.X), rim.Max(p => p.Y), (x, y) =>
        {
            bool inside = false;
            for (int i = 0, j = rim.Length - 1; i < rim.Length; j = i++)
            {
                if ((rim[i].Y > y) != (rim[j].Y > y)
                    && x < ((rim[j].X - rim[i].X) * (y - rim[i].Y) / (rim[j].Y - rim[i].Y)) + rim[i].X)
                {
                    inside = !inside;
                }
            }

            return inside;
        });
    }

    // The pixels of the box that holds a figure standing on this ground.
    public static Region Figure(Stage stage, Shot shot, Vector3 ground, float half = 0.5f, float height = 1.9f)
    {
        Vector2[] corners = [.. Enumerable.Range(0, 8).Select(i => Pixel(stage, shot, ground
            + new Vector3((i & 1) == 0 ? -half : half, (i & 2) == 0 ? 0f : height, (i & 4) == 0 ? -half : half)))];
        return Inside(shot, corners.Min(p => p.X), corners.Min(p => p.Y), corners.Max(p => p.X), corners.Max(p => p.Y), (_, _) => true);
    }

    private static Vector2 Pixel(Stage stage, Shot shot, Vector3 point) =>
        stage.ToPixel(point) * new Vector2(shot.Width / (float)stage.Render.ViewportSize.X, shot.Height / (float)stage.Render.ViewportSize.Y);

    private static Region Inside(Shot shot, float left, float top, float right, float bottom, Func<float, float, bool> holds)
    {
        List<(int, int)> pixels = [];
        for (int y = Math.Max((int)top, 0); y <= Math.Min((int)bottom, shot.Height - 1); y++)
        {
            for (int x = Math.Max((int)left, 0); x <= Math.Min((int)right, shot.Width - 1); x++)
            {
                if (holds(x + 0.5f, y + 0.5f))
                {
                    pixels.Add((x, y));
                }
            }
        }

        return new Region(pixels);
    }
}
