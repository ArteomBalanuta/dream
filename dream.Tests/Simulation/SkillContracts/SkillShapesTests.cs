using Dream.Simulation.Content;
using Dream.Simulation.Enemies;
using Dream.Simulation.SkillContracts;
using Dream.Tests.Utilities;
using OpenTK.Mathematics;
using Vector3 = OpenTK.Mathematics.Vector3;
using Xunit;

namespace Dream.Tests.Simulation.SkillContracts;

public sealed class SkillShapesTests
{
    private const string Cleave = "skill.cleave";
    private const string Bolt = "skill.bolt";
    private const string Mend = "skill.mend";
    private const string Whirlwind = "skill.whirlwind";
    private const string LeapSlam = "skill.leap-slam";
    private const string GroundSlam = "skill.ground-slam";
    private const string DashStrike = "skill.dash-strike";
    private const string Multishot = "skill.multishot";
    private const string FallingStar = "skill.falling-star";
    private const string FrostNova = "skill.frost-nova";
    private const string WarCry = "skill.war-cry";

    private static readonly string[] All =
    [
        Cleave, Bolt, Mend, Whirlwind, LeapSlam, GroundSlam, DashStrike, Multishot, FallingStar, FrostNova, WarCry,
    ];

    private static readonly Vector3 Eye = new(10f, 2f, 10f);
    private static readonly Vector3 Target = new(20f, 1f, 10f);

    private static SkillDefinition Skill(string key)
    {
        Assert.True(ContentCatalog.Shipped.TryGetSkill(key, out SkillDefinition skill));
        return skill;
    }

    // Facing +X, so that right is +Z, after a step of nothing.
    private static StrikePlace Place(Vector3? previousEye = null, Vector3? direction = null) =>
        new(Eye, previousEye ?? Eye, direction ?? Vector3.UnitX, Target);

    private static StrikeShape Strike(string key, int age, int bolt = 0, Vector3? previousEye = null)
    {
        Assert.True(SkillShapes.TryStrike(Skill(key), age, Place(previousEye), bolt, out StrikeShape shape));
        return shape;
    }

    // A point so far ahead, to the right and above the eye.
    private static Vector3 At(float ahead, float right = 0f, float up = 0f) => Eye + new Vector3(ahead, up, right);

    private static void AssertNear(Vector3 expected, Vector3 actual)
    {
        Assert.Equal(expected.X, actual.X, 4);
        Assert.Equal(expected.Y, actual.Y, 4);
        Assert.Equal(expected.Z, actual.Z, 4);
    }

    [Theory]
    [InlineData(Cleave, new[] { 8, 9, 10, 11, 12, 13 }, StrikeArea.Cone)]
    [InlineData(Whirlwind, new[] { 10, 30 }, StrikeArea.Ball)]
    [InlineData(LeapSlam, new[] { 50 }, StrikeArea.Ball)]
    [InlineData(GroundSlam, new[] { 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31, 32, 33, 34, 35, 36, 37, 38, 39, 40, 41, 42, 43, 44 }, StrikeArea.Lane)]
    [InlineData(DashStrike, new[] { 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21 }, StrikeArea.Lane)]
    [InlineData(Multishot, new[] { 15, 16, 17, 18, 19, 20, 21, 22 }, StrikeArea.Lane)]
    [InlineData(FallingStar, new[] { 56 }, StrikeArea.Ball)]
    [InlineData(FrostNova, new[] { 14, 15, 16, 17, 18, 19, 20, 21, 22 }, StrikeArea.Ball)]
    [InlineData(WarCry, new int[0], StrikeArea.None)]
    [InlineData(Bolt, new int[0], StrikeArea.None)]
    [InlineData(Mend, new int[0], StrikeArea.None)]
    public void Strikes_Fall_Only_On_Their_Ages(string key, int[] ages, StrikeArea area)
    {
        SkillDefinition skill = Skill(key);

        for (int age = -2; age <= 100; age++)
        {
            bool strikes = SkillShapes.TryStrike(skill, age, Place(), 0, out StrikeShape shape);

            Assert.True(ages.Contains(age) == strikes, $"{key} at age {age}");
            Assert.Equal(strikes ? area : StrikeArea.None, shape.Area);

            Assert.False(SkillShapes.TryStrike(skill, age, Place(), -1, out _));
            Assert.False(SkillShapes.TryStrike(skill, age, Place(), 5, out _));
            Assert.Equal(strikes && key == Multishot, SkillShapes.TryStrike(skill, age, Place(), 4, out _));
        }
    }

    [Fact]
    public void Edges_Of_Ball_Cone_And_Lane()
    {
        StrikeShape ball = Strike(Whirlwind, 10);
        Assert.Equal(Eye, ball.Centre);
        Assert.Equal(Vector3.Zero, ball.Direction);
        Assert.Equal(3f, ball.Outer);
        Edge(ball, At(2.99f), At(3.01f));
        Edge(ball, At(0f, up: 2.99f), At(0f, up: 3.01f));
        Edge(ball, At(-2.99f), At(-3.01f));

        Assert.Equal(2.5f, Strike(LeapSlam, 50).Outer);

        StrikeShape star = Strike(FallingStar, 56);
        Assert.Equal(new Vector3(20f, 2f, 10f), star.Centre);
        Assert.Equal(3f, star.Outer);

        // 120 degrees: 60 to each side.
        StrikeShape cone = Strike(Cleave, 8);
        Assert.Equal(Eye, cone.Centre);
        Assert.Equal(Vector3.UnitX, cone.Direction);
        Assert.Equal(3.5f, cone.Outer);
        Assert.Equal(0.5f, cone.MinDot, 4);
        Edge(cone, At(3.49f), At(3.51f));
        Edge(cone, At(1f, 1.72f), At(1f, 1.75f));
        Edge(cone, At(1f, -1.72f), At(1f, -1.75f));
        Edge(cone, At(0f, up: 3.49f), At(0f, up: 3.51f));
        Assert.True(SkillShapes.Contains(cone, At(3.7f), 0.25f));
        Assert.False(SkillShapes.Contains(cone, At(3.8f), 0.25f));

        // The wave at its strike: 0.5 behind to half a width ahead, 1.2 to each side, 2 up and down.
        StrikeShape wave = Strike(GroundSlam, 20);
        Assert.Equal(Eye, wave.Centre);
        Assert.Equal(Vector3.UnitX, wave.Direction);
        Assert.Equal(-0.5f, wave.Inner);
        Assert.Equal(1.2f, wave.Outer, 4);
        Assert.Equal(1.2f, wave.HalfWidth, 4);
        Assert.Equal(2f, wave.HalfHeight);
        Edge(wave, At(-0.49f), At(-0.51f));
        Edge(wave, At(1.19f), At(1.21f));
        Edge(wave, At(0.5f, 1.19f), At(0.5f, 1.21f));
        Edge(wave, At(0.5f, -1.19f), At(0.5f, -1.21f));
        Edge(wave, At(0.5f, up: 1.99f), At(0.5f, up: 2.01f));
        Edge(wave, At(0.5f, up: -1.99f), At(0.5f, up: -2.01f));

        // Half a metre behind where the front was a tick ago: 4.6 - 6.8 / 24.
        StrikeShape later = Strike(GroundSlam, 32);
        Assert.Equal(3.81667f, later.Inner, 4);
        Assert.Equal(4.6f, later.Outer, 4);

        // A bolt flies 1.75 m a tick and hits 0.25 m behind itself.
        StrikeShape bolt = Strike(Multishot, 18, bolt: 2);
        AssertNear(Vector3.UnitX, bolt.Direction);
        Assert.Equal(5f, bolt.Inner, 4);
        Assert.Equal(7f, bolt.Outer, 4);
        Assert.Equal(0.9f, bolt.HalfWidth, 4);
        Assert.Equal(1.5f, bolt.HalfHeight);
        Edge(bolt, At(5.01f), At(4.99f));
        Edge(bolt, At(6.99f), At(7.01f));
        Edge(bolt, At(6f, 0.89f), At(6f, 0.91f));
        Edge(bolt, At(6f, up: 1.49f), At(6f, up: 1.51f));

        Assert.True(SkillShapes.Contains(wave, At(1.4f, 1.4f, 2.2f), 0.25f));
        Assert.True(SkillShapes.Contains(wave, At(-0.7f), 0.25f));
        Assert.False(SkillShapes.Contains(wave, At(1.5f), 0.25f));
        Assert.False(SkillShapes.Contains(wave, At(0.5f, 1.5f), 0.25f));
        Assert.False(SkillShapes.Contains(wave, At(0.5f, up: 2.3f), 0.25f));
        Assert.True(SkillShapes.Contains(ball, At(3.2f), 0.25f));
        Assert.False(SkillShapes.Contains(ball, At(0f), -4f));
        Assert.False(SkillShapes.Contains(cone, At(0f), -4f));
        Assert.False(SkillShapes.Contains(default, Vector3.Zero));
    }

    private static void Edge(StrikeShape shape, Vector3 inside, Vector3 outside)
    {
        Assert.True(SkillShapes.Contains(shape, inside), $"{shape.Area} should hold {inside}");
        Assert.False(SkillShapes.Contains(shape, outside), $"{shape.Area} should not hold {outside}");
    }

    [Fact]
    public void The_Cone_Is_The_One_Cleave_Uses()
    {
        Vector3 facing = new Vector3(3f, 0f, -4f) / 5f;
        Assert.True(SkillShapes.TryStrike(
            Skill(Cleave), 8, Place(direction: new Vector3(3f, 2f, -4f)), 0, out StrikeShape cone));
        AssertNear(facing, cone.Direction);
        float minDot = MathF.Cos(MathHelper.DegreesToRadians(60f));

        int inside = 0;
        for (float x = -4f; x <= 4f; x += 0.37f)
        {
            for (float y = -4f; y <= 4f; y += 0.53f)
            {
                for (float z = -4f; z <= 4f; z += 0.41f)
                {
                    Vector3 point = Eye + new Vector3(x, y, z);
                    bool expected = EnemyRegistry.TryMeasureArc(Eye, cone.Direction, 3.5f, minDot, point, out _);

                    Assert.Equal(expected, SkillShapes.Contains(cone, point));
                    inside += expected ? 1 : 0;
                }
            }
        }

        Assert.True(inside > 100);
    }

    [Theory]
    [InlineData(0f, -1f, 1f)]         // stood still
    [InlineData(0.6f, -1f, 1.6f)]     // stepped 0.6 forward
    [InlineData(-0.6f, -1.6f, 1f)]    // was taken 0.6 back
    public void A_Dash_Covers_Its_Step_Either_Way(float step, float inner, float outer)
    {
        Vector3 previous = Eye - new Vector3(step, 0.7f, 0f);

        StrikeShape lane = Strike(DashStrike, 5, previousEye: previous);

        AssertNear(new Vector3(previous.X, Eye.Y, previous.Z), lane.Centre);
        Assert.Equal(inner, lane.Inner, 4);
        Assert.Equal(outer, lane.Outer, 4);
        Assert.Equal(1f, lane.HalfWidth);
        Assert.Equal(1.5f, lane.HalfHeight);
        Assert.True(SkillShapes.Contains(lane, At(0.99f)));
        Assert.True(SkillShapes.Contains(lane, At(-step - 0.99f)));
        Assert.False(SkillShapes.Contains(lane, At(MathF.Max(0f, -step) + 1.01f)));
        Assert.False(SkillShapes.Contains(lane, At(-MathF.Max(0f, step) - 1.01f)));
    }

    [Fact]
    public void Fronts_Never_Fall_Back()
    {
        Rises(age => SkillShapes.WaveFront(Skill(GroundSlam), age), 20f, 1.2f, 44f, 8f);
        Rises(age => SkillShapes.RingRadius(Skill(FrostNova), age), 14f, 0f, 22f, 5f);
        Rises(age => SkillShapes.BoltDistance(Skill(Multishot), age), 14f, 0f, 22f, 14f);

        Assert.Equal(0f, SkillShapes.WaveFront(Skill(GroundSlam), 19.99f));
        Assert.Equal(4.6f, SkillShapes.WaveFront(Skill(GroundSlam), 32f), 4);
        Assert.Equal(2.5f, SkillShapes.RingRadius(Skill(FrostNova), 18f), 4);
        Assert.Equal(7f, SkillShapes.BoltDistance(Skill(Multishot), 18f), 4);
        Assert.Equal(0f, Strike(FrostNova, 14).Outer);
        Assert.Equal(5f, Strike(FrostNova, 22).Outer, 4);

        foreach (string key in All)
        {
            Assert.True(key == GroundSlam || SkillShapes.WaveFront(Skill(key), 30f) == 0f);
            Assert.True(key == FrostNova || SkillShapes.RingRadius(Skill(key), 30f) == 0f);
            Assert.True(key == Multishot || SkillShapes.BoltDistance(Skill(key), 30f) == 0f);
        }
    }

    // 0 before the start, evenly from the first value to the whole, then the whole; in quarter ticks.
    private static void Rises(Func<float, float> front, float start, float first, float end, float whole)
    {
        float before = 0f;
        for (float age = start - 3f; age <= end + 3f; age += 0.25f)
        {
            float expected = age < start ? 0f
                : age >= end ? whole
                : first + ((whole - first) * (age - start) / (end - start));
            float actual = front(age);

            Assert.Equal(expected, actual, 4);
            Assert.True(actual >= before, $"fell at age {age}");
            before = actual;
        }
    }

    [Theory]
    [InlineData(Cleave, 3.5f)]
    [InlineData(Bolt, 0f)]
    [InlineData(Mend, 0f)]
    [InlineData(Whirlwind, 3f)]
    [InlineData(LeapSlam, 2.5f)]
    [InlineData(GroundSlam, 0f)]
    [InlineData(DashStrike, 0f)]
    [InlineData(Multishot, 0f)]
    [InlineData(FallingStar, 3f)]
    [InlineData(FrostNova, 5f)]
    [InlineData(WarCry, 0f)]
    public void The_Hit_Radius_Of_All_Eleven(string key, float radius) =>
        Assert.Equal(radius, SkillShapes.HitRadius(Skill(key)));

    [Fact]
    public void Bolts_Fan_From_Left_To_Right()
    {
        SkillDefinition five = Skill(Multishot);
        Vector3[] into = new Vector3[8];

        Assert.Equal(5, SkillShapes.BoltDirections(five, new Vector3(2f, 3f, 0f), into));
        float[] degrees = [-20f, -10f, 0f, 10f, 20f];
        for (int i = 0; i < 5; i++)
        {
            float angle = MathHelper.DegreesToRadians(degrees[i]);
            AssertNear(new Vector3(MathF.Cos(angle), 0f, MathF.Sin(angle)), into[i]);
            Assert.Equal(into[i], Strike(Multishot, 15, i).Direction);
        }

        Assert.Equal(1, SkillShapes.BoltDirections(five with { Bolts = 1 }, Vector3.UnitZ, into));
        AssertNear(Vector3.UnitZ, into[0]);

        Vector3[] two = new Vector3[2];
        Assert.Equal(2, SkillShapes.BoltDirections(five, Vector3.UnitX, two));
        Assert.True(two[0].Z < two[1].Z && two[1].Z < 0f);
        Assert.Equal(0, SkillShapes.BoltDirections(five, Vector3.UnitX, []));

        foreach (Vector3 bad in new[] { Vector3.Zero, Vector3.UnitY, new(float.NaN, 0f, 1f), new(1f, float.PositiveInfinity, 0f) })
        {
            Assert.Equal(0, SkillShapes.BoltDirections(five, bad, into));
        }

        Assert.Equal(0, SkillShapes.BoltDirections(Skill(Cleave), Vector3.UnitX, into));
        Assert.Equal(8, SkillShapes.MaxBolts);
    }

    [Fact]
    public void The_Whole_Holds_Every_Strike()
    {
        foreach (string key in All)
        {
            SkillDefinition skill = Skill(key);
            bool has = SkillShapes.TryWhole(skill, Place(), out StrikeShape whole);

            Assert.Equal(key is not (WarCry or Bolt or Mend), has);
            if (!has)
            {
                Assert.Equal(StrikeArea.None, whole.Area);
                continue;
            }

            for (int age = 0; age <= 80; age++)
            {
                for (int bolt = 0; bolt < 5; bolt++)
                {
                    if (!SkillShapes.TryStrike(skill, age, Place(), bolt, out StrikeShape strike))
                    {
                        continue;
                    }

                    foreach (Vector3 point in PointsOf(strike, middleLine: key == Multishot))
                    {
                        Assert.True(SkillShapes.Contains(whole, point, 0.001f), $"{key} at {age}: {point}");
                    }
                }
            }
        }

        StrikeShape wave = Whole(GroundSlam);
        Assert.Equal((-0.5f, 8f), (wave.Inner, wave.Outer));
        StrikeShape dash = Whole(DashStrike);
        Assert.Equal(Eye, dash.Centre);
        Assert.Equal((-1f, 6f), (dash.Inner, dash.Outer));
        Assert.Equal(5f, Whole(FrostNova).Outer);
        StrikeShape fan = Whole(Multishot);
        Assert.Equal(StrikeArea.Cone, fan.Area);
        Assert.Equal(14f, fan.Outer);
        Assert.Equal(MathF.Cos(MathHelper.DegreesToRadians(20f)), fan.MinDot, 4);
    }

    private static StrikeShape Whole(string key)
    {
        Assert.True(SkillShapes.TryWhole(Skill(key), Place(), out StrikeShape shape));
        return shape;
    }

    // Points on and inside the edges of a strike. Of a bolt: its middle line, ahead of the eye.
    private static IEnumerable<Vector3> PointsOf(StrikeShape shape, bool middleLine)
    {
        float[] parts = [0f, 0.5f, 1f];
        switch (shape.Area)
        {
            case StrikeArea.Ball:
                yield return shape.Centre;
                yield return shape.Centre + (Vector3.UnitX * shape.Outer);
                yield return shape.Centre - (Vector3.UnitZ * shape.Outer);
                yield return shape.Centre + (Vector3.UnitY * shape.Outer);
                break;

            case StrikeArea.Cone:
                foreach (float degrees in new[] { -59f, 0f, 59f })
                {
                    float angle = MathHelper.DegreesToRadians(degrees);
                    yield return shape.Centre + (new Vector3(MathF.Cos(angle), 0f, MathF.Sin(angle)) * shape.Outer);
                }

                break;

            default:
                Vector3 right = new(-shape.Direction.Z, 0f, shape.Direction.X);
                float inner = middleLine ? MathF.Max(0f, shape.Inner) : shape.Inner;
                foreach (float part in parts)
                {
                    Vector3 middle = shape.Centre + (shape.Direction * (inner + ((shape.Outer - inner) * part)));
                    yield return middle;
                    if (!middleLine)
                    {
                        yield return middle + (right * shape.HalfWidth);
                        yield return middle - (right * shape.HalfWidth) + (Vector3.UnitY * shape.HalfHeight);
                    }
                }

                break;
        }
    }

    [Fact]
    public void Extreme_Numbers_Never_Throw()
    {
        float[] numbers = [float.NaN, float.PositiveInfinity, float.NegativeInfinity, 1e30f, -1e30f, float.MaxValue];
        Vector3[] into = new Vector3[8];

        foreach (string key in All)
        {
            SkillDefinition skill = Skill(key);
            foreach (float number in numbers)
            {
                Vector3 bad = new(number, number, number);
                foreach (StrikePlace place in new[]
                {
                    Place() with { Eye = bad }, Place() with { PreviousEye = bad },
                    Place() with { Direction = bad }, Place() with { Target = bad },
                })
                {
                    foreach (int age in new[] { int.MinValue, 8, 10, 15, 20, 50, 56, int.MaxValue })
                    {
                        bool strikes = SkillShapes.TryStrike(skill, age, place, 0, out _);
                        Assert.False(strikes && !float.IsFinite(number));
                    }

                    bool whole = SkillShapes.TryWhole(skill, place, out _);
                    Assert.False(whole && !float.IsFinite(number));
                }

                _ = SkillShapes.WaveFront(skill, number);
                _ = SkillShapes.RingRadius(skill, number);
                _ = SkillShapes.BoltDistance(skill, number);
                _ = SkillShapes.BoltDirections(skill, bad, into);
                _ = SkillShapes.TryStrike(skill, 15, Place(), int.MaxValue, out _);

                if (!float.IsFinite(number))
                {
                    Assert.Equal(0f, SkillShapes.WaveFront(skill, number));
                    Assert.Equal(0f, SkillShapes.RingRadius(skill, number));
                    Assert.Equal(0f, SkillShapes.BoltDistance(skill, number));
                }
            }
        }

        foreach (string key in new[] { Cleave, GroundSlam, DashStrike, Multishot })
        {
            foreach (Vector3 direction in new[] { Vector3.Zero, Vector3.UnitY })
            {
                for (int age = 0; age <= 60; age++)
                {
                    Assert.False(SkillShapes.TryStrike(Skill(key), age, Place(direction: direction), 0, out _));
                }

                Assert.False(SkillShapes.TryWhole(Skill(key), Place(direction: direction), out _));
            }

            // A long direction is flattened like any other.
            Assert.True(SkillShapes.TryWhole(Skill(key), Place(direction: new Vector3(1e30f, 1e30f, 0f)), out StrikeShape far));
            AssertNear(Vector3.UnitX, far.Direction);
        }

        // TryMeasureArc alone would answer true for a height that is not a number.
        StrikeShape cone = Strike(Cleave, 8);
        StrikeShape ball = Strike(Whirlwind, 10);
        foreach (float number in numbers)
        {
            foreach (StrikeShape shape in new[] { cone, ball, Strike(GroundSlam, 20) })
            {
                Assert.False(SkillShapes.Contains(shape, new Vector3(Eye.X, number, Eye.Z)));
                Assert.False(SkillShapes.Contains(shape, new Vector3(number, number, number)));
                if (!float.IsFinite(number))
                {
                    Assert.False(SkillShapes.Contains(shape, Eye, number));
                }
            }
        }
    }

    [Fact]
    public void Members_Allocate_Nothing()
    {
        SkillDefinition[] skills = All.Select(Skill).ToArray();
        StrikePlace place = Place();
        Vector3[] into = new Vector3[8];
        int seen = 0;

        AllocationAssert.AtMost(0, () =>
        {
            foreach (SkillDefinition skill in skills)
            {
                for (int age = 0; age <= 60; age++)
                {
                    if (SkillShapes.TryStrike(skill, age, place, 0, out StrikeShape strike))
                    {
                        seen += SkillShapes.Contains(strike, Eye) ? 1 : 0;
                    }
                }

                seen += SkillShapes.TryWhole(skill, place, out _) ? 1 : 0;
                seen += SkillShapes.BoltDirections(skill, Vector3.UnitX, into);
                seen += (int)(SkillShapes.HitRadius(skill) + SkillShapes.WaveFront(skill, 30f) +
                    SkillShapes.RingRadius(skill, 18f) + SkillShapes.BoltDistance(skill, 18f));
            }
        });

        Assert.True(seen > 0);
    }
}
