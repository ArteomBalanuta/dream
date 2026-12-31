using Dream.Rendering.Lighting;
using Dream.Tests.Support;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Sun;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R021_ShapesAreReadableAtNightTests
{
    // Own reading, lenient, in steps of an 8-bit picture: "above black" is two steps, "differs" one.
    private const float AboveBlack = 2f / 255f;
    private const float Difference = 1f / 255f;

    [WorldLookFact("R021")]
    public void At_Midnight_Away_From_Every_Fire_Surfaces_Are_Above_Black_And_Differ_By_Facing()
    {
        SunDay day = SunDay.For("R021");
        Assert.True(day.CameraWalls.Length == 2, $"R021: looked for two wall directions facing the camera, found {day.CameraWalls.Length}");

        FrameLighting black = SurfaceLight.Example(Vector3.One, 0f, ambient: 0f);
        FrameLighting flat = SurfaceLight.Example(Vector3.One, 0f, ambient: 0.02f);
        foreach (Vector3 wall in day.CameraWalls)
        {
            Assert.False(Readable(black, wall), "R021: the measure accepts a black wall");
            Assert.False(Readable(flat, wall), "R021: the measure accepts one light on both faces");
        }

        Assert.False(Readable(Enumerable.Repeat(0f, 100).ToArray()), "R021: the measure accepts a black picture");
        Assert.False(Readable(Enumerable.Repeat(0.02f, 100).ToArray()), "R021: the measure accepts a picture of one tone");

        foreach (Vector3 wall in day.CameraWalls)
        {
            Assert.True(
                Readable(day.AtNight, wall),
                $"R021: looked for a wall facing {wall} above {AboveBlack:0.000} at midnight that differs by {Difference:0.000} from the one facing away; "
                + $"measured {Wall(day.AtNight, wall):0.0000} and {Wall(day.AtNight, -wall):0.0000}");
        }

        Assert.True(day.FiresNotPutOut == null, $"R021: looked for a picture outside every fire, but the fires could not be put out: {day.FiresNotPutOut}");
        Assert.True(day.FireLightsLeft == 0, $"R021: looked for a picture outside every fire; {day.FireLightsLeft} fire lights were still there");
        Assert.True(day.MidnightWithoutFires.Length > 0, "R021: looked for a midnight picture and got none");
        float[] sorted = [.. day.MidnightWithoutFires.Order()];
        Assert.True(
            Readable(day.MidnightWithoutFires),
            $"R021: looked for a picture outside every fire with a median above {AboveBlack:0.000} and shapes a tenth to nine tenths "
            + $"at least {AboveBlack:0.000} apart; measured median {sorted[sorted.Length / 2]:0.0000}, "
            + $"tenth {sorted[sorted.Length / 10]:0.0000}, nine tenths {sorted[sorted.Length * 9 / 10]:0.0000}");
    }

    private static float Wall(in FrameLighting light, Vector3 wall) => SurfaceLight.Luma(SurfaceLight.World(light, wall));

    private static bool Readable(in FrameLighting light, Vector3 wall) =>
        Wall(light, wall) >= AboveBlack && MathF.Abs(Wall(light, wall) - Wall(light, -wall)) >= Difference;

    private static bool Readable(float[] lumas)
    {
        float[] sorted = [.. lumas.Order()];
        return sorted[sorted.Length / 2] >= AboveBlack && sorted[sorted.Length * 9 / 10] - sorted[sorted.Length / 10] >= AboveBlack;
    }
}
