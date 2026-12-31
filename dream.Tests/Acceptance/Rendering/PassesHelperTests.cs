using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.Rendering;

/// <summary>Each measure of the pass tests on a made-up shape it must accept and one it must refuse.</summary>
public sealed class PassesHelperTests
{
    private const int Side = 16;

    [Fact]
    public void Added_TakesACoveredPixelThatChanged_AndNotAnUnchangedOrUncoveredOne()
    {
        PassesPicture bare = Picture();
        PassesPicture with = Picture();
        Paint(with, 2, 3, red: .5f, depth: .5f);
        Paint(with, 4, 4, red: .5f, depth: 1f);
        Paint(with, 5, 5, red: .01f, depth: .5f);
        Paint(bare, 5, 5, red: 0f, depth: .5f);

        PassesMask added = with.Added(bare);

        Assert.Equal([new Vector2(2.5f, 3.5f)], added.Points());
        Assert.Equal(0, with.Added(with).Count);
    }

    [Fact]
    public void Recoloured_SeesColourAlone()
    {
        PassesPicture wall = Picture();
        PassesPicture marked = Picture();
        Paint(marked, 1, 1, red: .5f, depth: 1f);

        Assert.Equal(1, marked.Recoloured(wall).Count);
        Assert.Equal(0, wall.Recoloured(wall).Count);
    }

    [Fact]
    public void DistanceTo_IsSmallBesideTheShape_AndLargeAwayFromIt()
    {
        PassesMask shape = Square(2, 2, 3);

        Assert.True(shape.DistanceTo(new Vector2(6f, 3f)) <= 2f);
        Assert.True(shape.DistanceTo(new Vector2(14f, 14f)) > 6f);
        Assert.Equal(float.PositiveInfinity, new PassesMask(Side, Side).DistanceTo(Vector2.Zero));
    }

    [Fact]
    public void CountNear_CountsOnlyTheMembersInReach()
    {
        PassesMask shape = Square(2, 2, 3);

        Assert.Equal(9, shape.CountNear(new Vector2(3.5f, 3.5f), 2f));
        Assert.Equal(0, shape.CountNear(new Vector2(12f, 12f), 2f));
    }

    [Fact]
    public void ShareNear_TellsAShapeAlongTheSlotFromOneElsewhere()
    {
        (Vector2, Vector2)[] slot = [(new Vector2(2f, 3.5f), new Vector2(6f, 3.5f))];

        Assert.Equal(1f, Square(2, 2, 3).ShareNear(slot, 2f));
        Assert.Equal(0f, Square(11, 11, 3).ShareNear(slot, 2f));
        Assert.Equal(0f, new PassesMask(Side, Side).ShareNear(slot, 2f));
    }

    [Fact]
    public void Without_And_And_SplitAGrownShapeFromTheOldOne()
    {
        PassesMask small = Square(2, 2, 3);
        PassesMask grown = Square(2, 2, 4);

        Assert.Equal(7, grown.Without(small).Count);
        Assert.Equal(0, small.Without(grown).Count);
        Assert.Equal(9, grown.And(small).Count);
    }

    [Fact]
    public void Projection_PutsThePointAheadInTheMiddle_AndAPointToTheRightRightOfIt()
    {
        Matrix4 viewProjection = Matrix4.LookAt(new Vector3(0f, 0f, 5f), Vector3.Zero, Vector3.UnitY)
            * Matrix4.CreatePerspectiveFieldOfView(1f, 1f, 1f, 10f);

        Vector2 ahead = PassesProjection.ToPixels(Vector3.Zero, in viewProjection, 100, 100);
        Vector2 right = PassesProjection.ToPixels(Vector3.UnitX, in viewProjection, 100, 100);

        Assert.InRange((ahead - new Vector2(50f, 50f)).Length, 0f, .01f);
        Assert.True(right.X > 60f);
        Assert.True(PassesProjection.ToDepth(Vector3.UnitZ, in viewProjection)
            < PassesProjection.ToDepth(Vector3.Zero, in viewProjection));
    }

    private static PassesPicture Picture()
    {
        float[] depth = new float[Side * Side];
        Array.Fill(depth, 1f);
        return new PassesPicture(Side, Side, new float[Side * Side * 4], depth);
    }

    private static void Paint(PassesPicture picture, int x, int y, float red, float depth)
    {
        int pixel = y * Side + x;
        picture.Colour[pixel * 4] = red;
        picture.Depth[pixel] = depth;
    }

    private static PassesMask Square(int left, int bottom, int size)
    {
        PassesMask mask = new(Side, Side);
        for (int y = bottom; y < bottom + size; y++)
        {
            for (int x = left; x < left + size; x++)
            {
                mask.Set(x, y);
            }
        }

        return mask;
    }
}
