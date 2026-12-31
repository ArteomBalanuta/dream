using Dream.Simulation.SkillContracts;
using Dream.Simulation.World;
using Dream.Tests.Utilities;
using Vector3 = OpenTK.Mathematics.Vector3;
using Xunit;

namespace Dream.Tests.Simulation.SkillContracts;

public sealed class LandingCheckTests
{
    private const int Caster = 1;

    // Standing on the floor, whose top is at 1.
    private static readonly Vector3 Body = new(0.5f, 1.5f, 0.5f);

    private static Map FreeFloor() =>
        new(physics: null, generateStartupTerrain: false, width: 40, height: 16, depth: 40, headless: true);

    private static Vector3 Ahead(float metres) => new(Body.X + metres, 1f, Body.Z);

    private static LandingResult Leap(Map map, Vector3 point, float range = 7f) =>
        LandingCheck.ForLeap(map, Body, point, range, new SkillFigureSet(), Caster);

    [Fact]
    public void A_Free_Place_In_Range_Is_Reached()
    {
        Map map = FreeFloor();

        foreach (float metres in new[] { 3f, 7f, 7.2f })
        {
            LandingResult result = Leap(map, Ahead(metres));

            Assert.Equal(LandingProblem.None, result.Problem);
            Assert.False(result.Shortened);
            Assert.Equal(Ahead(metres) + new Vector3(0f, 0.5f, 0f), result.Place);
            Assert.Equal(Ahead(metres), result.Ground);
        }
    }

    [Fact]
    public void Beyond_The_Tolerance_Is_Out_Of_Range()
    {
        Map map = FreeFloor();

        Assert.Equal(LandingProblem.OutOfRange, Leap(map, Ahead(7.3f)).Problem);
        Assert.Equal(LandingProblem.OutOfRange, Leap(map, Ahead(12f)).Problem);
        // Measured on the ground plane, along both axes together: 5.2 by 5.2 is 7.35.
        Assert.Equal(LandingProblem.OutOfRange, Leap(map, new Vector3(Body.X + 5.2f, 1f, Body.Z + 5.2f)).Problem);
        Assert.Equal(LandingProblem.None, Leap(map, new Vector3(Body.X - 5f, 1f, Body.Z - 5f)).Problem);
    }

    [Fact]
    public void Checking_The_Ground_Again_Gives_The_Same_Place()
    {
        Map map = FreeFloor();
        LandingResult first = Leap(map, new Vector3(3.5f, 1f, -2.5f));

        LandingResult again = Leap(map, first.Ground);

        Assert.Equal(LandingProblem.None, again.Problem);
        Assert.Equal(first.Place, again.Place);
        Assert.Equal(first.Place - new Vector3(0f, 0.5f, 0f), first.Ground);
    }

    [Fact]
    public void A_Point_Too_Far_Moves_Straight_In()
    {
        Vector3 body = new(1f, 1.5f, 1f);

        Assert.Equal(new Vector3(8f, 1f, 1f), LandingCheck.MoveIntoRange(body, new Vector3(11f, 1f, 1f), 7f));
        Assert.Equal(new Vector3(1f, 3f, -6f), LandingCheck.MoveIntoRange(body, new Vector3(1f, 3f, -20f), 7f));

        Vector3 slanted = LandingCheck.MoveIntoRange(body, new Vector3(31f, 1f, 41f), 5f);
        Assert.Equal(4f, slanted.X, 4);
        Assert.Equal(1f, slanted.Y);
        Assert.Equal(5f, slanted.Z, 4);

        // The tolerance does not count here.
        Assert.Equal(8f, LandingCheck.MoveIntoRange(body, new Vector3(8.2f, 1f, 1f), 7f).X, 4);

        Vector3[] inRange = [new(8f, 1f, 1f), new(3f, -2f, 2f), new(1f, 40f, 1f), body];
        Assert.All(inRange, point => Assert.Equal(point, LandingCheck.MoveIntoRange(body, point, 7f)));

        Assert.Equal(new Vector3(1f, 1f, 1f), LandingCheck.MoveIntoRange(body, new Vector3(11f, 1f, 1f), 0f));
        Assert.Equal(new Vector3(1f, 1f, 1f), LandingCheck.MoveIntoRange(body, new Vector3(11f, 1f, 1f), -3f));
        Assert.Equal(body, LandingCheck.MoveIntoRange(body, body, 0f));
    }

    [Fact]
    public void Moving_In_Survives_Extreme_Numbers()
    {
        Vector3 body = new(0f, 1.5f, 0f);

        Assert.Equal(new Vector3(7f, 1f, 0f), LandingCheck.MoveIntoRange(body, new Vector3(1e30f, 1f, 0f), 7f));

        Vector3 diagonal = LandingCheck.MoveIntoRange(body, new Vector3(float.MaxValue, 1f, -float.MaxValue), 7f);
        Assert.Equal(4.95f, diagonal.X, 2);
        Assert.Equal(-4.95f, diagonal.Z, 2);

        Vector3 far = new(10f, 1f, 0f);
        Assert.Equal(body, LandingCheck.MoveIntoRange(body, new Vector3(float.NaN, 1f, 0f), 7f));
        Assert.Equal(body, LandingCheck.MoveIntoRange(body, new Vector3(10f, float.PositiveInfinity, 0f), 7f));
        Assert.Equal(body, LandingCheck.MoveIntoRange(body, far, float.NaN));
        Assert.Equal(body, LandingCheck.MoveIntoRange(body, far, float.PositiveInfinity));
        Assert.True(float.IsNaN(LandingCheck.MoveIntoRange(new Vector3(float.NaN, 0f, 0f), far, 7f).X));
    }

    [Fact]
    public void Extreme_Numbers_Never_Throw()
    {
        Map map = FreeFloor();
        SkillFigureSet figures = new();

        foreach (float bad in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
        {
            Vector3 broken = new(bad, 1f, 0f);
            Assert.Equal(LandingProblem.Invalid, LandingCheck.ForLeap(map, broken, Ahead(3f), 7f, figures, Caster).Problem);
            Assert.Equal(LandingProblem.Invalid, Leap(map, broken).Problem);
            Assert.Equal(LandingProblem.Invalid, Leap(map, new Vector3(1f, bad, 0f)).Problem);
            Assert.Equal(LandingProblem.Invalid, Leap(map, new Vector3(1f, 1f, bad)).Problem);
            Assert.Equal(LandingProblem.Invalid, Leap(map, Ahead(3f), bad).Problem);
        }

        Assert.Equal(LandingProblem.OutOfRange, Leap(map, new Vector3(1e30f, 1f, 1e30f)).Problem);
        Assert.Equal(LandingProblem.OutOfRange, Leap(map, new Vector3(float.MaxValue, 1f, -float.MaxValue)).Problem);
        Assert.Equal(LandingProblem.OutOfRange, Leap(map, Ahead(3f), -1e30f).Problem);
    }

    [Fact]
    public void Members_Allocate_Nothing()
    {
        Map map = FreeFloor();
        SkillFigureSet figures = new();
        figures.Add(new SkillFigure(2, new Vector3(5f, 1f, 5f), false));
        float seen = 0f;

        AllocationAssert.AtMost(0, () =>
        {
            LandingResult near = LandingCheck.ForLeap(map, Body, Ahead(3f), 7f, figures, Caster);
            LandingResult far = LandingCheck.ForLeap(map, Body, Ahead(12f), 7f, figures, Caster);
            seen += near.Ground.X + (int)far.Problem + LandingCheck.MoveIntoRange(Body, Ahead(12f), 7f).X;
        });

        Assert.True(seen > 0f);
    }
}
