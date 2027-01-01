using Dream.Client.Skills;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Client.Skills;

public class SkillAimTests
{
    private static readonly Vector3 Feet = new(2f, 1f, 3f);

    private static float Flat(Vector3 point) => new Vector2(point.X - Feet.X, point.Z - Feet.Z).Length;

    [Fact]
    public void A_Point_Inside_Range_Stays()
    {
        Vector3 point = new(6f, 1.5f, 3f);

        Assert.Equal(point, SkillAim.ClampToRange(Feet, point, 7f));
        Assert.Equal(Feet, SkillAim.ClampToRange(Feet, Feet, 7f));
    }

    [Theory]
    [InlineData(9f)]      // the edge itself keeps a small margin too
    [InlineData(62f)]
    [InlineData(1e30f)]
    public void A_Far_Point_Moves_Into_Range(float x)
    {
        Vector3 moved = SkillAim.ClampToRange(Feet, new Vector3(x, 1f, 3f), 7f);

        Assert.Equal(8.95f, moved.X, 3);
        Assert.Equal(1f, moved.Y);
        Assert.Equal(3f, moved.Z, 3);
    }

    [Fact]
    public void Every_Direction_Stays_Within_The_Servers_Tolerance()
    {
        for (int degrees = 0; degrees < 360; degrees += 7)
        {
            float angle = MathHelper.DegreesToRadians(degrees);
            Vector3 point = Feet + new Vector3(MathF.Cos(angle) * 60f, 0f, MathF.Sin(angle) * 60f);

            float distance = Flat(SkillAim.ClampToRange(Feet, point, 7f));

            Assert.InRange(distance, 6.9f, 7f);
        }
    }

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void A_Point_That_Is_No_Number_Becomes_The_Feet(float x)
    {
        Assert.Equal(Feet, SkillAim.ClampToRange(Feet, new Vector3(x, 1f, 3f), 7f));
    }

    [Fact]
    public void The_Direction_Is_Flat_And_Falls_Back_To_The_Facing()
    {
        Assert.Equal(Vector3.UnitX, SkillAim.DirectionTo(Feet, Feet + new Vector3(3f, 2f, 0f), Vector3.UnitZ));
        Assert.Equal(Vector3.UnitZ, SkillAim.DirectionTo(Feet, Feet + new Vector3(0.005f, 0f, 0f), Vector3.UnitZ));
    }
}
