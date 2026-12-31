using System;
using System.Linq;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.Rendering;

/// <summary>Each measure of the look tests on a made-up picture it must accept and one it must refuse.</summary>
public sealed class LookHelperTests
{
    private const int Side = 8;

    // A grey square from 2,2 to 5,5 before an empty ground, changed by paint.
    private static LookPicture Square(Func<int, int, Vector3, Vector3>? paint = null, int from = 2, int to = 5)
    {
        float[] colour = new float[Side * Side * 3];
        float[] depth = Enumerable.Repeat(1f, Side * Side).ToArray();
        for (int y = from; y <= to; y++)
        {
            for (int x = from; x <= to; x++)
            {
                Vector3 c = paint?.Invoke(x, y, new Vector3(.3f)) ?? new Vector3(.3f);
                int i = (y * Side) + x;
                (colour[i * 3], colour[(i * 3) + 1], colour[(i * 3) + 2]) = (c.X, c.Y, c.Z);
                depth[i] = .5f;
            }
        }

        return new LookPicture(Side, Side, colour, depth);
    }

    private static bool OnEdge(int x, int y) => x is 2 or 5 || y is 2 or 5;

    [Fact]
    public void AddedSeesAThingAndNotTheSamePictureAgain()
    {
        LookPicture without = Square(from: 2, to: 3);

        Assert.True(Square().Added(without) >= LookPicture.SeenPixels);
        Assert.Equal(0, Square().Added(Square()));
        Assert.Equal(0, Square().Differing(Square()));
    }

    [Fact]
    public void EdgeIsTheRimOfTheSquareAndNotItsInside()
    {
        LookPicture square = Square();

        bool[] edge = square.Edge(square.CoveredMask());

        Assert.Equal(12, edge.Count(set => set));
        Assert.False(edge[(3 * Side) + 3]);
    }

    [Fact]
    public void ReddenedAcceptsARedSquareAndRefusesABrighterGreyOne()
    {
        LookPicture grey = Square();
        bool[] mask = grey.CoveredMask();

        Assert.True(Square((_, _, c) => c + new Vector3(.2f, 0f, 0f)).ReddenedBy(grey, mask) > .1f);
        Assert.Equal(0f, Square((_, _, c) => c + new Vector3(.2f)).ReddenedBy(grey, mask), 3);
    }

    [Fact]
    public void BrightenedAcceptsALitEdgeAndRefusesADarkOne()
    {
        LookPicture grey = Square();
        bool[] edge = grey.Edge(grey.CoveredMask());
        LookPicture lit = Square((x, y, c) => OnEdge(x, y) ? c + new Vector3(.1f) : c);
        LookPicture dark = Square((x, y, c) => OnEdge(x, y) ? c - new Vector3(.1f) : c);

        Assert.True(lit.BrightenedBy(grey, edge) > .05f);
        Assert.Equal(0, lit.Darkened(grey, edge));
        Assert.True(dark.BrightenedBy(grey, edge) < 0f);
        Assert.Equal(12, dark.Darkened(grey, edge));
    }

    [Fact]
    public void TowardsAcceptsTheAccentsHueAndRefusesTheOpposite()
    {
        LookPicture grey = Square();
        bool[] mask = grey.CoveredMask();
        Vector3 accent = new(.66f, .82f, 1.05f);

        Assert.True(LookPicture.Towards(Square((_, _, c) => c * accent).HueShift(grey, mask), accent) > 0f);
        Assert.True(LookPicture.Towards(Square((_, _, c) => c * new Vector3(1.05f, .82f, .66f)).HueShift(grey, mask), accent) < 0f);
        Assert.Equal(0f, LookPicture.Towards(Square((_, _, c) => c * .5f).HueShift(grey, mask), accent), 4);
    }

    [Fact]
    public void ADepthMapCountsANearerSurface()
    {
        LookPicture empty = new(2, 2, [], [1f, 1f, 1f, 1f]);
        LookPicture caster = new(2, 2, [], [.4f, 1f, 1f, 1f]);

        Assert.Equal(1, caster.Added(empty));
        Assert.Equal(0, empty.Added(empty));
    }

    [Fact]
    public void TheFortyMixturesWearEveryWornItemAndAreAllDifferent()
    {
        string?[][] figures = LookMixTests.Fixed().ToArray();

        Assert.Equal(40, figures.Select(worn => string.Join(' ', worn)).Distinct().Count());
        Assert.Equal(LookItems.Worn.Order(), figures.SelectMany(worn => worn.OfType<string>()).Distinct().Order());
        Assert.Equal(21, LookMixTests.Pairs().Count());
    }
}
