using System;
using System.Collections.Generic;
using System.Linq;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.Rendering;

/// <summary>
/// One picture of the figure, or one depth map: colour (three floats a pixel; empty for a depth map) and depth.
/// A pixel is covered where depth is below 1. The measures compare two pictures of one size.
/// </summary>
internal sealed record LookPicture(int Width, int Height, float[] Colour, float[] Depth)
{
    /// <summary>Chosen: the fewest pixels a player can see of a thing at the game's size, a 2 x 2 dot.</summary>
    public const int SeenPixels = 4;

    /// <summary>Chosen: half an 8-bit step; two pictures closer than this look the same.</summary>
    public const float SameColour = .5f / 255f;

    /// <summary>Chosen: above the rounding of a 32-bit depth buffer; anything farther apart is another surface.</summary>
    public const float SameDepth = 1e-6f;

    public int Pixels => Width * Height;

    public bool Covered(int pixel) => Depth[pixel] < 1f;

    private bool Differs(LookPicture other, int pixel)
    {
        if (MathF.Abs(Depth[pixel] - other.Depth[pixel]) > SameDepth)
        {
            return true;
        }

        for (int c = 0; c < 3 && Colour.Length > 0; c++)
        {
            if (MathF.Abs(Colour[(pixel * 3) + c] - other.Colour[(pixel * 3) + c]) > SameColour)
            {
                return true;
            }
        }

        return false;
    }

    public bool[] CoveredMask()
    {
        bool[] mask = new bool[Pixels];
        for (int i = 0; i < mask.Length; i++)
        {
            mask[i] = Covered(i);
        }

        return mask;
    }

    /// <summary>The pixels a thing shows in: covered here, and unlike the picture without it.</summary>
    public bool[] AddedMask(LookPicture without)
    {
        bool[] mask = new bool[Pixels];
        for (int i = 0; i < mask.Length; i++)
        {
            mask[i] = Covered(i) && Differs(without, i);
        }

        return mask;
    }

    public int Added(LookPicture without) => AddedMask(without).Count(set => set);

    public int Differing(LookPicture other) => Enumerable.Range(0, Pixels).Count(i => Differs(other, i));

    /// <summary>The mask's pixels with a neighbour outside it: the drawn edge of a thing.</summary>
    public bool[] Edge(bool[] mask)
    {
        bool[] edge = new bool[Pixels];
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                int i = (y * Width) + x;
                edge[i] = mask[i] && (x == 0 || y == 0 || x == Width - 1 || y == Height - 1
                    || !mask[i - 1] || !mask[i + 1] || !mask[i - Width] || !mask[i + Width]);
            }
        }

        return edge;
    }

    private float Channel(int pixel, int c) => Colour[(pixel * 3) + c];

    private float Brightness(int pixel) => (Channel(pixel, 0) + Channel(pixel, 1) + Channel(pixel, 2)) / 3f;

    private float Redness(int pixel) => Channel(pixel, 0) - ((Channel(pixel, 1) + Channel(pixel, 2)) / 2f);

    /// <summary>How much redder the mask's pixels are on average than in <paramref name="before"/>; 0 for an empty mask.</summary>
    public float ReddenedBy(LookPicture before, bool[] mask) => Mean(mask, i => Redness(i) - before.Redness(i));

    /// <summary>How much brighter the mask's pixels are on average than in <paramref name="before"/>.</summary>
    public float BrightenedBy(LookPicture before, bool[] mask) => Mean(mask, i => Brightness(i) - before.Brightness(i));

    /// <summary>The pixels of the mask that are darker than in <paramref name="before"/> by more than an 8-bit step.</summary>
    public int Darkened(LookPicture before, bool[] mask) =>
        Enumerable.Range(0, Pixels).Count(i => mask[i] && before.Brightness(i) - Brightness(i) > 1f / 255f);

    /// <summary>
    /// The mean colour of the mask here over that of <paramref name="before"/>, channel by channel, with the change of
    /// brightness divided out, so that only the change of hue is left. One for no change.
    /// </summary>
    public Vector3 HueShift(LookPicture before, bool[] mask)
    {
        Vector3 ratio = new(
            Mean(mask, i => Channel(i, 0)) / MathF.Max(1e-6f, before.Mean(mask, i => before.Channel(i, 0))),
            Mean(mask, i => Channel(i, 1)) / MathF.Max(1e-6f, before.Mean(mask, i => before.Channel(i, 1))),
            Mean(mask, i => Channel(i, 2)) / MathF.Max(1e-6f, before.Mean(mask, i => before.Channel(i, 2))));
        return WithoutBrightness(ratio);
    }

    /// <summary>Above zero when a hue shift goes the way of <paramref name="target"/>, a colour ratio.</summary>
    public static float Towards(Vector3 shift, Vector3 target) =>
        Vector3.Dot(shift - Vector3.One, WithoutBrightness(target) - Vector3.One);

    private static Vector3 WithoutBrightness(Vector3 ratio) => ratio / MathF.Max(1e-6f, (ratio.X + ratio.Y + ratio.Z) / 3f);

    private float Mean(bool[] mask, Func<int, float> value)
    {
        float sum = 0f;
        int count = 0;
        for (int i = 0; i < mask.Length; i++)
        {
            if (mask[i])
            {
                sum += value(i);
                count++;
            }
        }

        return count == 0 ? 0f : sum / count;
    }
}

/// <summary>Gathers the failures of a loop and reports them together, at most twenty lines.</summary>
internal sealed class LookFailures(string requirement)
{
    private const int Shown = 20;
    private readonly List<string> _lines = [];

    public void Add(string line) => _lines.Add(line);

    public void Assert()
    {
        if (_lines.Count > 0)
        {
            Xunit.Assert.Fail($"{requirement}: {_lines.Count} failure(s)\n{string.Join('\n', _lines.Take(Shown))}");
        }
    }
}
