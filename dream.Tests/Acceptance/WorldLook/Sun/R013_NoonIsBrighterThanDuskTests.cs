using Dream.Rendering.Lighting;
using Dream.Tests.Support;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Sun;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R013_NoonIsBrighterThanDuskTests
{
    // The requirement's table: noon is at least 1.25 times dusk.
    private const float LeastRatio = 1.25f;

    [WorldLookFact("R013")]
    public void The_Light_On_Ground_Walls_And_Figure_Is_Clearly_Stronger_At_Noon_Than_At_Dusk()
    {
        SunDay day = SunDay.For("R013");
        Assert.True(day.CameraWalls.Length == 2, $"R013: looked for two wall directions facing the camera, found {day.CameraWalls.Length}");

        FrameLighting high = SurfaceLight.Example(day.TowardCamera + Vector3.UnitY, 1f);
        FrameLighting low = SurfaceLight.Example(day.TowardCamera + Vector3.UnitY, 0.3f, ambient: 0.1f);
        Assert.True(TooDim(day, high, low).Count == 0, "R013: the measure refuses a noon several times brighter than its dusk");

        List<string> dim = TooDim(day, day.AtNoon, day.AtDusk);
        Assert.True(
            dim.Count == 0,
            $"R013: looked for noon light at least {LeastRatio} times the light at dusk on ground, walls and figure; measured {string.Join("; ", dim)}");
    }

    private static List<string> TooDim(SunDay day, FrameLighting noon, FrameLighting dusk)
    {
        List<(string Name, float Noon, float Dusk)> surfaces =
        [
            ("ground", Ground(noon), Ground(dusk)),
            .. day.CameraWalls.Select(wall => ($"wall {wall}", Wall(noon, wall), Wall(dusk, wall))),
            ("figure", Figure(noon, day.TowardCamera), Figure(dusk, day.TowardCamera)),
        ];
        return [.. surfaces.Where(s => !(s.Noon >= LeastRatio * s.Dusk && s.Noon > 0f))
            .Select(s => $"{s.Name} noon {s.Noon:0.000}, dusk {s.Dusk:0.000}")];
    }

    private static float Ground(in FrameLighting light) => SurfaceLight.Luma(SurfaceLight.World(light, Vector3.UnitY));

    private static float Wall(in FrameLighting light, Vector3 wall) => SurfaceLight.Luma(SurfaceLight.World(light, wall));

    private static float Figure(in FrameLighting light, Vector3 side) => SurfaceLight.Luma(SurfaceLight.Figure(light, side));
}
