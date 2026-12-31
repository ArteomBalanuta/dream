using System.Text;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.Figure;

/// <summary>The measures of the body's tests on made-up shapes: each accepts a good one and refuses a bad one.</summary>
public sealed class BodyHelperTests
{
    private const int Side = 20;

    [Fact]
    public void AGapOfOnePixelIsAcceptedAndOfTwoIsRefused()
    {
        bool[] bare = Square(2, 18);
        bool[] hairline = (bool[])bare.Clone();
        bool[] gap = (bool[])bare.Clone();
        bool[] slimmer = Square(3, 17);
        for (int x = 0; x < Side; x++)
        {
            hairline[(9 * Side) + x] = false;
            gap[(9 * Side) + x] = false;
            gap[(10 * Side) + x] = false;
        }

        Assert.Equal(0, BodyGaps.WiderThanOnePixel(bare, hairline, Side, Side));
        Assert.Equal(0, BodyGaps.WiderThanOnePixel(bare, slimmer, Side, Side));
        Assert.True(BodyGaps.WiderThanOnePixel(bare, gap, Side, Side) > 0);
    }

    [Fact]
    public void HeightsAreReadFromTheVertices()
    {
        (float low, float high) = BodyGlb.Heights(Glb([new(0f, -.25f, 0f), new(1f, 2f, 0f), new(0f, 1f, 5f)]));

        Assert.Equal(-.25f, low);
        Assert.Equal(2f, high);
    }

    [Fact]
    public void APointWithinOnePixelLandsAndOneTwoAwayDoesNot()
    {
        Vector2 centre = BodyScreen.Pixel(new Vector3(0f, BodyScreen.EyeAboveCentre, 0f));

        Assert.True(BodyScreen.Lands(centre, new Vector2(BodyScreen.Width / 2f, BodyScreen.Height / 2f)));
        Assert.False(BodyScreen.Lands(centre + new Vector2(0f, 2f), centre));
    }

    private static bool[] Square(int from, int to)
    {
        bool[] mask = new bool[Side * Side];
        for (int y = from; y < to; y++)
        {
            for (int x = from; x < to; x++)
            {
                mask[(y * Side) + x] = true;
            }
        }

        return mask;
    }

    private static byte[] Glb(Vector3[] points)
    {
        byte[] json = Encoding.UTF8.GetBytes(
            "{\"meshes\":[{\"primitives\":[{\"attributes\":{\"POSITION\":0}}]}]," +
            $"\"accessors\":[{{\"bufferView\":0,\"count\":{points.Length}}}],\"bufferViews\":[{{}}]}}");
        using MemoryStream stream = new();
        using BinaryWriter writer = new(stream);
        writer.Write("glTF"u8);
        writer.Write(2);
        writer.Write(28 + json.Length + (points.Length * 12));
        writer.Write(json.Length);
        writer.Write("JSON"u8);
        writer.Write(json);
        writer.Write(points.Length * 12);
        writer.Write("BIN\0"u8);
        foreach (Vector3 point in points)
        {
            writer.Write(point.X);
            writer.Write(point.Y);
            writer.Write(point.Z);
        }

        writer.Flush();
        return stream.ToArray();
    }
}
