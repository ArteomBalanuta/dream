using System.Numerics;
using Dream.Rendering.World;
using Dream.Simulation.World.Geometry;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Ground;

// Measures of a 256 x 256 tile as plain numbers: whether one direction or one repeat distance dominates it, and which
// material's colour it has.
internal static class TileMeasure
{
    public const int Size = 256;

    // Own bars, lenient, between what made pictures give: plain and smooth noise at most 2.3 and 0.1, stripes (also
    // under grain) and worms at least 3.2 (stripes) and 0.5.
    public const double DirectionBar = 2.6;
    public const double RepeatBar = 0.25;

    // The mean colours of the four tiles at the base 7257adee: "its mean colour is nearest its own material".
    private static readonly (GeometryMaterialId Material, double R, double G, double B)[] BaseColours =
    [
        (GeometryMaterialId.Grass, 0.1576, 0.1709, 0.1382),
        (GeometryMaterialId.Dirt, 0.2240, 0.1994, 0.1767),
        (GeometryMaterialId.Sand, 0.2283, 0.2144, 0.1940),
        (GeometryMaterialId.Stone, 0.1890, 0.1922, 0.1809),
    ];

    public static void AssertReadsAsItsMaterial(string id, GeometryMaterialId material)
    {
        StaticTerrainMaterialRole role = material == GeometryMaterialId.Grass
            ? StaticTerrainMaterialRole.Top
            : StaticTerrainMaterialRole.Single;
        string path = StaticTerrainMaterialCatalog.Resolve(material, role).TexturePath;
        Assert.True(File.Exists(path), $"{id}: looked for the tile of {material}, found no file at {path}");
        using Image<Rgb24> image = Image.Load<Rgb24>(path);
        Assert.True(image.Width == Size && image.Height == Size,
            $"{id}: looked for a {Size} px tile of {material}, measured {image.Width} x {image.Height}");

        double[,] luma = new double[Size, Size];
        double r = 0, g = 0, b = 0;
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                Rgb24 p = image[x, y];
                luma[y, x] = ((0.2126 * p.R) + (0.7152 * p.G) + (0.0722 * p.B)) / 255d;
                r += p.R / 255d;
                g += p.G / 255d;
                b += p.B / 255d;
            }
        }

        AssertNoPattern(id, material.ToString(), luma);
        const double Pixels = Size * Size;
        GeometryMaterialId nearest = Nearest(r / Pixels, g / Pixels, b / Pixels);
        Assert.True(nearest == material,
            $"{id}: looked for the mean colour of {material}, measured ({r / Pixels:0.000}, {g / Pixels:0.000}, {b / Pixels:0.000}), nearest {nearest}");
    }

    public static void AssertNoPattern(string id, string what, double[,] luma)
    {
        double direction = Direction(luma);
        double repeat = Repeat(luma);
        Assert.True(direction <= DirectionBar && repeat <= RepeatBar,
            $"{id}: looked for {what} without stripes or worms (direction <= {DirectionBar}, repeat <= {RepeatBar}), measured direction {direction:0.00}, repeat {repeat:0.000}");
    }

    // The striped and the worm-like picture are refused, noise passes, and another material's colour is not taken for it.
    public static void AssertTheMeasureDiscriminates(string id, GeometryMaterialId material)
    {
        foreach ((string name, double[,] bad) in new[]
        {
            ("stripes", Stripes(noise: 0d)), ("stripes under grain", Stripes(noise: 0.5)), ("worms", Worms()),
        })
        {
            Assert.True(Direction(bad) > DirectionBar || Repeat(bad) > RepeatBar,
                $"{id}: looked for a measure that refuses {name}, measured direction {Direction(bad):0.00}, repeat {Repeat(bad):0.000}");
        }

        AssertNoPattern(id, "plain noise", Noise());

        foreach ((GeometryMaterialId other, double r, double g, double b) in BaseColours)
        {
            Assert.Equal(other, Nearest(r, g, b));
        }

        (GeometryMaterialId _, double wrongR, double wrongG, double wrongB) =
            BaseColours.First(colour => colour.Material != material);
        Assert.NotEqual(material, Nearest(wrongR, wrongG, wrongB));
    }

    private static GeometryMaterialId Nearest(double r, double g, double b) => BaseColours
        .MinBy(c => ((c.R - r) * (c.R - r)) + ((c.G - g) * (c.G - g)) + ((c.B - b) * (c.B - b)))
        .Material;

    // The strongest of 18 gradient directions against the mean one, after a 5 x 5 blur that takes the grain away: 1 for
    // none, 6 for stripes (three neighbouring bins share a peak).
    private static double Direction(double[,] luma)
    {
        double[,] soft = new double[Size, Size];
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                for (int dy = -2; dy <= 2; dy++)
                {
                    for (int dx = -2; dx <= 2; dx++)
                    {
                        soft[y, x] += luma[Wrap(y + dy), Wrap(x + dx)] / 25d;
                    }
                }
            }
        }

        double[] bins = new double[18];
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                double gx = soft[y, Wrap(x + 1)] - soft[y, Wrap(x - 1)];
                double gy = soft[Wrap(y + 1), x] - soft[Wrap(y - 1), x];
                double angle = Math.Atan2(gy, gx);
                angle = angle < 0 ? angle + Math.PI : angle;
                bins[(int)(angle / Math.PI * 18) % 18] += (gx * gx) + (gy * gy);
            }
        }

        double mean = bins.Average();
        if (mean <= 0)
        {
            return 0;
        }

        return Enumerable.Range(0, 18).Max(i => (bins[(i + 17) % 18] + bins[i] + bins[(i + 1) % 18]) / 3d) / mean;
    }

    // How far the autocorrelation, averaged over all directions, rises again after having fallen: a repeat distance.
    private static double Repeat(double[,] luma)
    {
        Complex[,] spectrum = new Complex[Size, Size];
        double mean = 0;
        foreach (double value in luma)
        {
            mean += value / (Size * Size);
        }

        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                spectrum[y, x] = luma[y, x] - mean;
            }
        }

        Transform(spectrum, inverse: false);
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                double magnitude = spectrum[y, x].Magnitude;
                spectrum[y, x] = magnitude * magnitude;
            }
        }

        Transform(spectrum, inverse: true);
        double zero = spectrum[0, 0].Real;
        if (zero <= 0)
        {
            return 0;
        }

        double[] sum = new double[(Size / 2) + 1];
        int[] count = new int[(Size / 2) + 1];
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                int dx = Math.Min(x, Size - x);
                int dy = Math.Min(y, Size - y);
                int radius = (int)Math.Sqrt((dx * dx) + (dy * dy));
                if (radius <= Size / 2)
                {
                    sum[radius] += spectrum[y, x].Real / zero;
                    count[radius]++;
                }
            }
        }

        double low = 1, rise = 0;
        for (int radius = 1; radius <= Size / 2; radius++)
        {
            double value = sum[radius] / count[radius];
            low = Math.Min(low, value);
            rise = Math.Max(rise, value - low);
        }

        return rise;
    }

    private static int Wrap(int i) => (i + Size) % Size;

    private static double[,] Noise()
    {
        Random random = new(1);
        double[,] picture = new double[Size, Size];
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                picture[y, x] = random.NextDouble();
            }
        }

        return picture;
    }

    // Slanted stripes that tile, 24 px or so apart, with a share of grain.
    private static double[,] Stripes(double noise)
    {
        double[,] grain = Noise();
        double[,] picture = new double[Size, Size];
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                double wave = 0.5 + (0.5 * Math.Sin(2 * Math.PI * ((10 * x) + (5 * y)) / Size));
                picture[y, x] = ((1 - noise) * wave) + (noise * grain[y, x]);
            }
        }

        return picture;
    }

    // Wiggly lines of one width in every direction: noise of which only a narrow ring of frequencies is left.
    private static double[,] Worms()
    {
        double[,] grain = Noise();
        Complex[,] spectrum = new Complex[Size, Size];
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                spectrum[y, x] = grain[y, x] - 0.5;
            }
        }

        Transform(spectrum, inverse: false);
        const double Ring = 10;
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                double fx = x < Size / 2 ? x : x - Size;
                double fy = y < Size / 2 ? y : y - Size;
                double off = (Math.Sqrt((fx * fx) + (fy * fy)) - Ring) / (0.12 * Ring);
                spectrum[y, x] *= Math.Exp(-off * off);
            }
        }

        Transform(spectrum, inverse: true);
        double[,] picture = new double[Size, Size];
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                picture[y, x] = spectrum[y, x].Real;
            }
        }

        return picture;
    }

    // A radix 2 Fourier transform of rows, then columns, in place.
    private static void Transform(Complex[,] data, bool inverse)
    {
        Complex[] line = new Complex[Size];
        for (int pass = 0; pass < 2; pass++)
        {
            for (int i = 0; i < Size; i++)
            {
                for (int j = 0; j < Size; j++)
                {
                    line[j] = pass == 0 ? data[i, j] : data[j, i];
                }

                Transform(line, inverse);
                for (int j = 0; j < Size; j++)
                {
                    if (pass == 0)
                    {
                        data[i, j] = line[j];
                    }
                    else
                    {
                        data[j, i] = line[j];
                    }
                }
            }
        }
    }

    private static void Transform(Complex[] line, bool inverse)
    {
        for (int i = 1, j = 0; i < line.Length; i++)
        {
            int bit = line.Length >> 1;
            for (; (j & bit) != 0; bit >>= 1)
            {
                j ^= bit;
            }

            j |= bit;
            if (i < j)
            {
                (line[i], line[j]) = (line[j], line[i]);
            }
        }

        for (int length = 2; length <= line.Length; length <<= 1)
        {
            Complex step = Complex.FromPolarCoordinates(1, (inverse ? 2 : -2) * Math.PI / length);
            for (int start = 0; start < line.Length; start += length)
            {
                Complex turn = Complex.One;
                for (int i = 0; i < length / 2; i++)
                {
                    Complex a = line[start + i];
                    Complex b = line[start + i + (length / 2)] * turn;
                    line[start + i] = a + b;
                    line[start + i + (length / 2)] = a - b;
                    turn *= step;
                }
            }
        }
    }
}
