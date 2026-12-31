using Dream.Rendering.Lighting;
using Dream.Tests.Support;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Sun;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R012_NoonSunLightsTheFiguresTests
{
    // Own reading of "lit by the sun", lenient: five steps of an 8-bit picture on a white figure.
    private const float LeastSun = 0.02f;

    [WorldLookFact("R012")]
    public void At_Noon_An_Upright_Figure_Gets_Sunlight_On_The_Side_The_Camera_Sees()
    {
        SunDay day = SunDay.For("R012");
        Assert.True(day.CameraWalls.Length == 2, $"R012: looked for the side of a figure facing the camera, found {day.CameraWalls.Length} walls facing it");
        Vector3 side = day.TowardCamera;

        FrameLighting fromTheCamera = SurfaceLight.Example(side + Vector3.UnitY, 1f);
        Assert.True(Lit(fromTheCamera, side), "R012: the measure refuses a sun from the camera's side");

        float sun = SurfaceLight.Luma(SurfaceLight.SunOnFigure(day.AtNoon, side));
        Assert.True(
            Lit(day.AtNoon, side),
            $"R012: looked for sunlight that adds at least {LeastSun} at noon to the side of a figure facing the camera; "
            + $"measured {sun:0.000} above the {SurfaceLight.Luma(SurfaceLight.Figure(day.AtNoon, side)) - sun:0.000} it has without the sun");
    }

    // More than the ambient alone and more than the floor that actors never go below.
    private static bool Lit(in FrameLighting light, Vector3 side) =>
        SurfaceLight.Luma(SurfaceLight.SunOnFigure(light, side)) >= LeastSun;
}
