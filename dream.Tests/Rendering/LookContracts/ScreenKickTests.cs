using System.IO;
using Dream.Rendering.LookContracts;
using Dream.Tests.Integration;
using Dream.Tests.Utilities;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.LookContracts;

public sealed class ScreenKickTests
{
    private const float Tolerance = 1e-6f;

    [Fact]
    public void At_Rest_Nothing_Moves()
    {
        ScreenKick kick = new();
        Assert.Equal(Vector2.Zero, kick.Shift);
        Assert.Equal(1f, kick.CoverScale);

        kick.Set(new Vector2(0.004f, -0.002f));
        kick.Clear();

        Assert.Equal(Vector2.Zero, kick.Shift);
        Assert.Equal(1f, kick.CoverScale);
    }

    [Theory]
    [InlineData(0.001f, -0.002f, 0.001f, -0.002f)]
    [InlineData(-0.006f, 0f, -0.006f, 0f)]
    [InlineData(1e-30f, 0f, 1e-30f, 0f)]
    [InlineData(0.007f, 0f, 0.006f, 0f)]
    [InlineData(3f, 4f, 0.0036f, 0.0048f)]
    [InlineData(-4f, -3f, -0.0048f, -0.0036f)]
    [InlineData(0.0059f, 0.0059f, 0.004242641f, 0.004242641f)]
    [InlineData(1.5e38f, -2e38f, 0.0036f, -0.0048f)]
    [InlineData(float.MaxValue, float.MaxValue, 0.004242641f, 0.004242641f)]
    [InlineData(0f, float.MinValue, 0f, -0.006f)]
    public void A_Long_Shift_Keeps_Its_Direction(float x, float y, float expectedX, float expectedY)
    {
        ScreenKick kick = new();

        kick.Set(new Vector2(x, y));

        Assert.InRange(kick.Shift.X, expectedX - Tolerance, expectedX + Tolerance);
        Assert.InRange(kick.Shift.Y, expectedY - Tolerance, expectedY + Tolerance);
        Assert.InRange(kick.Shift.Length, 0f, 0.006f + Tolerance);
    }

    [Theory]
    [InlineData(float.NaN, 0.001f)]
    [InlineData(0.001f, float.NaN)]
    [InlineData(float.PositiveInfinity, 0f)]
    [InlineData(0f, float.NegativeInfinity)]
    [InlineData(float.NaN, float.PositiveInfinity)]
    public void Not_Finite_Is_Zero(float x, float y)
    {
        ScreenKick kick = new();
        kick.Set(new Vector2(0.004f, 0.002f));

        kick.Set(new Vector2(x, y));

        Assert.Equal(Vector2.Zero, kick.Shift);
        Assert.Equal(1f, kick.CoverScale);
    }

    [Theory]
    [InlineData(1f)]
    [InlineData(4f / 3f)]
    [InlineData(16f / 9f)]
    [InlineData(32f / 9f)]
    public void The_Cover_Shows_No_Edge(float aspect)
    {
        ScreenKick kick = new();
        Vector2[] corners = [new(0f, 0f), new(1f, 0f), new(0f, 1f), new(1f, 1f)];
        Vector2 centre = new(0.5f, 0.5f);

        for (int degrees = 0; degrees < 360; degrees++)
        {
            float angle = MathHelper.DegreesToRadians(degrees);
            kick.Set(new Vector2(MathF.Cos(angle), MathF.Sin(angle)));

            foreach (Vector2 uv in corners)
            {
                Vector2 read = (uv - centre) / kick.CoverScale + centre - new Vector2(kick.Shift.X / aspect, kick.Shift.Y);

                Assert.InRange(read.X, -Tolerance, 1f + Tolerance);
                Assert.InRange(read.Y, -Tolerance, 1f + Tolerance);
            }
        }
    }

    [Fact]
    public void Members_Allocate_Nothing()
    {
        ScreenKick kick = new();

        AllocationAssert.AtMost(0, () =>
        {
            kick.Set(new Vector2(3f, 4f));
            _ = kick.Shift;
            _ = kick.CoverScale;
            kick.Set(new Vector2(float.NaN, 0f));
            kick.Clear();
        });
    }

    [Fact]
    public void The_Scene_Holds_One_Kick()
    {
        string source = PartialClassSource.Read(Path.Combine(RepoRoot.Find(), "dream", "Client", "Scenes", "PlayScene.cs"));

        Assert.Contains("private readonly ScreenKick _screenKick = new();", source);
    }
}
