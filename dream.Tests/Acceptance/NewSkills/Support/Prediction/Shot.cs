using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills.Support.Prediction;

// A picture as numbers, first row at the top.
internal sealed class Shot(int width, int height, float[] bottomUp)
{
    public int Width { get; } = width;

    public int Height { get; } = height;

    public Vector3 this[int x, int y]
    {
        get
        {
            int i = (((Height - 1 - y) * Width) + x) * 3;
            return new Vector3(bottomUp[i], bottomUp[i + 1], bottomUp[i + 2]);
        }
    }

    public static float Luma(Vector3 rgb) => (0.2126f * rgb.X) + (0.7152f * rgb.Y) + (0.0722f * rgb.Z);

    // The mean colour of a rectangle, cut off at the edge of the picture.
    public Vector3 Mean(int x, int y, int width, int height)
    {
        Vector3 sum = Vector3.Zero;
        int count = 0;
        for (int row = Math.Max(y, 0); row < Math.Min(y + height, Height); row++)
        {
            for (int column = Math.Max(x, 0); column < Math.Min(x + width, Width); column++)
            {
                sum += this[column, row];
                count++;
            }
        }

        Assert.True(count > 0, $"the rectangle {x},{y} {width}x{height} lies outside the picture");
        return sum / count;
    }

    // For looking at a picture while a test is written; never left in a test.
    public void Save(string path)
    {
        using SixLabors.ImageSharp.Image<SixLabors.ImageSharp.PixelFormats.Rgb24> image = new(Width, Height);
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                Vector3 c = Vector3.Clamp(this[x, y], Vector3.Zero, Vector3.One) * 255f;
                image[x, y] = new SixLabors.ImageSharp.PixelFormats.Rgb24((byte)c.X, (byte)c.Y, (byte)c.Z);
            }
        }

        SixLabors.ImageSharp.ImageExtensions.SaveAsPng(image, path);
    }
}
