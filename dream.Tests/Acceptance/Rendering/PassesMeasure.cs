using OpenTK.Mathematics;

namespace Dream.Tests.Acceptance.Rendering;

/// <summary>What a test reads back from one drawing: colour (RGBA) and depth, rows from the bottom.</summary>
internal sealed record PassesPicture(int Width, int Height, float[] Colour, float[] Depth)
{
    // Chosen: 5 of the 255 steps of a screen channel, about the smallest difference a player can tell.
    public const float ColourStep = .02f;

    // Chosen: well above the noise of a 32-bit depth buffer and far below any surface a figure adds.
    public const float DepthStep = 1e-6f;

    public bool IsCovered(int pixel) => Depth[pixel] < 1f;

    /// <summary>The pixels that this picture covers and that look or lie differently from <paramref name="without"/>.</summary>
    public PassesMask Added(PassesPicture without)
    {
        PassesMask mask = new(Width, Height);
        for (int i = 0; i < Depth.Length; i++)
        {
            mask.Bits[i] = IsCovered(i)
                && (MathF.Abs(Depth[i] - without.Depth[i]) > DepthStep || ColourDiffers(i, without));
        }

        return mask;
    }

    public PassesMask Covered()
    {
        PassesMask mask = new(Width, Height);
        for (int i = 0; i < Depth.Length; i++)
        {
            mask.Bits[i] = IsCovered(i);
        }

        return mask;
    }

    /// <summary>The pixels of another colour than in <paramref name="other"/>, whatever their depth.</summary>
    public PassesMask Recoloured(PassesPicture other)
    {
        PassesMask mask = new(Width, Height);
        for (int i = 0; i < Depth.Length; i++)
        {
            mask.Bits[i] = ColourDiffers(i, other);
        }

        return mask;
    }

    private bool ColourDiffers(int pixel, PassesPicture other)
    {
        for (int channel = 0; channel < 3; channel++)
        {
            int at = pixel * 4 + channel;
            if (MathF.Abs(Colour[at] - other.Colour[at]) > ColourStep)
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>A set of pixels of a picture or texels of a shadow map.</summary>
internal sealed class PassesMask(int width, int height)
{
    public int Width { get; } = width;

    public int Height { get; } = height;

    public bool[] Bits { get; } = new bool[width * height];

    public int Count => Bits.Count(bit => bit);

    public void Set(int x, int y) => Bits[y * Width + x] = true;

    public PassesMask Without(PassesMask other) => Combine(other, (a, b) => a && !b);

    public PassesMask And(PassesMask other) => Combine(other, (a, b) => a && b);

    /// <summary>The members, each at the centre of its pixel.</summary>
    public IEnumerable<Vector2> Points()
    {
        for (int i = 0; i < Bits.Length; i++)
        {
            if (Bits[i])
            {
                yield return new Vector2(i % Width + .5f, i / Width + .5f);
            }
        }
    }

    /// <summary>How far the nearest member lies from <paramref name="point"/>; infinity for an empty set.</summary>
    public float DistanceTo(Vector2 point)
    {
        float best = float.PositiveInfinity;
        foreach (Vector2 member in Points())
        {
            best = MathF.Min(best, (member - point).Length);
        }

        return best;
    }

    /// <summary>How many members lie within <paramref name="radius"/> of <paramref name="point"/>.</summary>
    public int CountNear(Vector2 point, float radius) => Points().Count(member => (member - point).Length <= radius);

    /// <summary>The share of members within <paramref name="radius"/> of any of the segments; 0 for an empty set.</summary>
    public float ShareNear(IReadOnlyList<(Vector2 A, Vector2 B)> segments, float radius)
    {
        int all = 0, near = 0;
        foreach (Vector2 member in Points())
        {
            all++;
            if (segments.Any(segment => Distance(member, segment.A, segment.B) <= radius))
            {
                near++;
            }
        }

        return all == 0 ? 0f : (float)near / all;
    }

    private static float Distance(Vector2 point, Vector2 a, Vector2 b)
    {
        Vector2 along = b - a;
        float length = along.LengthSquared;
        float t = length > 0f ? Math.Clamp(Vector2.Dot(point - a, along) / length, 0f, 1f) : 0f;
        return (point - (a + along * t)).Length;
    }

    private PassesMask Combine(PassesMask other, Func<bool, bool, bool> keep)
    {
        PassesMask mask = new(Width, Height);
        for (int i = 0; i < Bits.Length; i++)
        {
            mask.Bits[i] = keep(Bits[i], other.Bits[i]);
        }

        return mask;
    }
}

internal static class PassesProjection
{
    /// <summary>Where a world point falls on a target of this size, rows from the bottom (row vectors).</summary>
    public static Vector2 ToPixels(Vector3 world, in Matrix4 viewProjection, int width, int height)
    {
        Vector4 clip = new Vector4(world, 1f) * viewProjection;
        return new Vector2((clip.X / clip.W * .5f + .5f) * width, (clip.Y / clip.W * .5f + .5f) * height);
    }

    /// <summary>The depth-buffer value of a world point.</summary>
    public static float ToDepth(Vector3 world, in Matrix4 viewProjection)
    {
        Vector4 clip = new Vector4(world, 1f) * viewProjection;
        return clip.Z / clip.W * .5f + .5f;
    }
}
