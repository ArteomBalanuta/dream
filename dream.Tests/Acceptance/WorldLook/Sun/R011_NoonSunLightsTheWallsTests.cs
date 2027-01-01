using Dream.Rendering.Lighting;
using Dream.Tests.Support;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Sun;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R011_NoonSunLightsTheWallsTests
{
    // Own reading of "lit by the sun", lenient: five steps of an 8-bit picture on a white wall.
    private const float LeastSun = 0.02f;

    [WorldLookFact("R011")]
    public void At_Noon_Both_Walls_That_The_Camera_Sees_Get_Sunlight()
    {
        SunDay day = SunDay.For("R011");
        Assert.True(day.CameraWalls.Length == 2, $"R011: looked for two wall directions facing the camera, found {day.CameraWalls.Length}");

        FrameLighting fromTheCamera = SurfaceLight.Example(day.TowardCamera + Vector3.UnitY, 1f);
        foreach (Vector3 wall in day.CameraWalls)
        {
            Assert.True(Lit(fromTheCamera, wall), $"R011: the measure refuses a sun from the camera's side on the wall {wall}");
        }

        foreach (Vector3 wall in day.CameraWalls)
        {
            float sun = SurfaceLight.Luma(SurfaceLight.SunOnWorld(day.AtNoon, wall));
            Assert.True(
                Lit(day.AtNoon, wall),
                $"R011: looked for direct sunlight of at least {LeastSun} at noon on the wall facing {wall}, which the camera sees; "
                + $"measured {sun:0.000} (ambient alone {SurfaceLight.Luma(SurfaceLight.Ambient(day.AtNoon, wall)):0.000})");
        }
    }

    private static bool Lit(in FrameLighting light, Vector3 wall) =>
        SurfaceLight.Luma(SurfaceLight.SunOnWorld(light, wall)) >= LeastSun;
}
