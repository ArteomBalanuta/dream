using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills.Support.Cost;

// How far the picture has moved against a reference, in pixels. Small patches with much detail are searched for again
// in the later picture, and the answer is the median of how far they went, so that a few patches behind an effect or in
// swaying grass do not count, and so that a push that enlarges the picture counts as well as one that slides it.
// The edges of the picture are compared, not its colours, so that a change of light is no movement.
internal sealed class PictureShift
{
    private const int Patch = 24;
    private const int Reach = 5;
    private const int Step = 28;
    private const int Candidates = 60;
    private const int Kept = 24;
    private const int Needed = 8;

    // A patch that moves by itself more than this while nothing is cast is left out.
    private const float Restless = 0.3f;

    private readonly int _width;
    private readonly int _height;
    private readonly (float[] X, float[] Y) _reference;
    private readonly List<(int X, int Y)> _patches;

    // reference: the picture before the cast. away: pixels that no patch lies near, for the caster and the place struck.
    public PictureShift(string id, Shot reference, IReadOnlyList<Shot> idle, params Vector2[] away)
    {
        (_width, _height) = (reference.Width, reference.Height);
        _reference = Edges(reference);
        List<(int X, int Y, float Detail)> found = [];
        // Between the bars of the HUD at the top and at the bottom.
        for (int y = (int)(_height * 0.16f); y < _height * 0.70f; y += Step)
        {
            for (int x = 40; x < _width - 40 - Patch; x += Step)
            {
                Vector2 centre = new(x + (Patch / 2), y + (Patch / 2));
                if (away.All(point => Vector2.Distance(point, centre) > _height * 0.22f))
                {
                    found.Add((x, y, Detail(x, y)));
                }
            }
        }

        _patches = [.. found.OrderByDescending(p => p.Detail).Take(Candidates).Select(p => (p.X, p.Y))];
        float[] worst = new float[_patches.Count];
        foreach (Shot picture in idle)
        {
            (float[] X, float[] Y) edges = Edges(picture);
            for (int i = 0; i < _patches.Count; i++)
            {
                worst[i] = MathF.Max(worst[i], Moved(edges, _patches[i]));
            }
        }

        _patches = [.. _patches.Where((_, i) => worst[i] < Restless).Take(Kept)];
        Assert.True(_patches.Count >= Needed, $"{id}: looked for still detail in the picture to follow, found {_patches.Count} patches");
    }

    public float Of(Shot picture)
    {
        (float[] X, float[] Y) edges = Edges(picture);
        float[] moved = [.. _patches.Select(patch => Moved(edges, patch)).Order()];
        return moved[moved.Length / 2];
    }

    // The same picture moved by whole pixels, for the good example of the measure.
    public static Shot Slid(Shot picture, int right, int down)
    {
        float[] pixels = new float[picture.Width * picture.Height * 3];
        for (int y = 0; y < picture.Height; y++)
        {
            for (int x = 0; x < picture.Width; x++)
            {
                Vector3 c = picture[Math.Clamp(x - right, 0, picture.Width - 1), Math.Clamp(y - down, 0, picture.Height - 1)];
                int i = (((picture.Height - 1 - y) * picture.Width) + x) * 3;
                (pixels[i], pixels[i + 1], pixels[i + 2]) = (c.X, c.Y, c.Z);
            }
        }

        return new Shot(picture.Width, picture.Height, pixels);
    }

    // The measure sees a slide of 2 pixels of a made-up picture, sees it through a brighter light, and nothing in a still one.
    public static void CheckMeasure(string id)
    {
        Random random = new(7);
        float[] coarse = [.. Enumerable.Range(0, 81 * 55).Select(_ => random.NextSingle())];
        float[] pixels = new float[320 * 216 * 3];
        for (int i = 0; i < 320 * 216; i++)
        {
            float value = coarse[((i / 320 / 4) * 81) + (i % 320 / 4)];
            (pixels[3 * i], pixels[(3 * i) + 1], pixels[(3 * i) + 2]) = (value, value, value);
        }

        Shot still = new(320, 216, pixels);
        Shot brighter = new(320, 216, [.. pixels.Select(v => v + 0.2f)]);
        PictureShift measure = new(id, still, [still]);
        Assert.True(measure.Of(still) < 0.1f, $"{id}: the measure saw a still picture move");
        Assert.True(measure.Of(brighter) < 0.1f, $"{id}: the measure saw a change of light as movement");
        Assert.True(MathF.Abs(measure.Of(Slid(still, 2, 0)) - 2f) < 0.3f, $"{id}: the measure missed a slide of 2 pixels");
        Assert.True(MathF.Abs(measure.Of(Slid(still, 0, -2)) - 2f) < 0.3f, $"{id}: the measure missed a lift of 2 pixels");
    }

    private float Detail(int left, int top)
    {
        float sum = 0f;
        for (int y = top; y < top + Patch; y++)
        {
            for (int x = left; x < left + Patch; x++)
            {
                int i = (y * _width) + x;
                sum += (_reference.X[i] * _reference.X[i]) + (_reference.Y[i] * _reference.Y[i]);
            }
        }

        return sum;
    }

    private float Moved((float[] X, float[] Y) edges, (int X, int Y) patch)
    {
        const int Side = (2 * Reach) + 1;
        Span<float> errors = stackalloc float[Side * Side];
        // Staying where it was is asked first, and every other place is given up as soon as it is worse.
        float best = Error(edges, patch, 0, 0, float.MaxValue);
        (int bestX, int bestY) = (0, 0);
        for (int dy = -Reach; dy <= Reach; dy++)
        {
            for (int dx = -Reach; dx <= Reach; dx++)
            {
                float error = Error(edges, patch, dx, dy, best);
                if (error < best)
                {
                    (best, bestX, bestY) = (error, dx, dy);
                }
            }
        }

        float x = bestX + Between(edges, patch, bestX, bestY, 1, 0, best);
        float y = bestY + Between(edges, patch, bestX, bestY, 0, 1, best);
        return MathF.Sqrt((x * x) + (y * y));
    }

    // The part of a pixel beside the best whole one, from a parabola through its neighbours.
    private float Between((float[] X, float[] Y) edges, (int X, int Y) patch, int x, int y, int stepX, int stepY, float best)
    {
        if (Math.Abs((x * stepX) + (y * stepY)) >= Reach || best == 0f)
        {
            return 0f;
        }

        float before = Error(edges, patch, x - stepX, y - stepY, float.MaxValue);
        float after = Error(edges, patch, x + stepX, y + stepY, float.MaxValue);
        float curve = before - (2f * best) + after;
        return curve > 0f ? Math.Clamp(0.5f * (before - after) / curve, -0.5f, 0.5f) : 0f;
    }

    private float Error((float[] X, float[] Y) edges, (int X, int Y) patch, int dx, int dy, float limit)
    {
        float sum = 0f;
        for (int y = patch.Y; y < patch.Y + Patch && sum < limit; y++)
        {
            int from = (y * _width) + patch.X;
            int to = ((y + dy) * _width) + patch.X + dx;
            for (int i = 0; i < Patch; i++)
            {
                float a = edges.X[to + i] - _reference.X[from + i];
                float b = edges.Y[to + i] - _reference.Y[from + i];
                sum += (a * a) + (b * b);
            }
        }

        return sum;
    }

    private static (float[] X, float[] Y) Edges(Shot picture)
    {
        (int width, int height) = (picture.Width, picture.Height);
        float[] light = new float[width * height];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                light[(y * width) + x] = Shot.Luma(picture[x, y]);
            }
        }

        float[] across = new float[light.Length];
        float[] down = new float[light.Length];
        for (int y = 1; y < height - 1; y++)
        {
            for (int x = 1; x < width - 1; x++)
            {
                int i = (y * width) + x;
                across[i] = light[i + 1] - light[i - 1];
                down[i] = light[i + width] - light[i - width];
            }
        }

        return (across, down);
    }
}
