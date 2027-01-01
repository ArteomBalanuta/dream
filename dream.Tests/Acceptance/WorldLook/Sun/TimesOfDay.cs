using Dream.Rendering.Lighting;
using OpenTK.Mathematics;

namespace Dream.Tests.Acceptance.WorldLook.Sun;

// The measures R018 and R019 share: the requirement's table gives them one row, "each pair differs in hue or in direction
// ... and no step between neighbouring minutes jumps".
internal static class TimesOfDay
{
    // Own reading, lenient: a step no eye would call a jump from one minute of the day to the next. The base's largest
    // is about half of it, at sunrise.
    public const float MostStep = 0.1f;

    // Own reading, lenient: how far apart two chromaticities and two directions have to be to count as different.
    private const float LeastHue = 0.02f;
    private const float LeastDegrees = 20f;

    private static readonly string[] Names = ["dawn", "noon", "dusk", "night"];

    private static readonly Vector3[] Faces =
        [Vector3.UnitX, -Vector3.UnitX, Vector3.UnitY, -Vector3.UnitY, Vector3.UnitZ, -Vector3.UnitZ];

    // The pairs of dawn, noon, dusk and night that differ neither in hue nor in direction.
    public static List<string> Alike(FrameLighting[] times)
    {
        List<string> alike = [];
        for (int a = 0; a < times.Length; a++)
        {
            for (int b = a + 1; b < times.Length; b++)
            {
                float hue = (Hue(times[a]) - Hue(times[b])).Length;
                float degrees = DegreesApart(times[a], times[b]);
                if (hue < LeastHue && degrees < LeastDegrees)
                {
                    alike.Add($"{Names[a]} and {Names[b]} {hue:0.000} apart in hue and {degrees:0} degrees apart");
                }
            }
        }

        return alike;
    }

    // Whether two times of day are lit from one side, whatever the colour of their light.
    public static bool OneDirection(in FrameLighting first, in FrameLighting second) => DegreesApart(first, second) < LeastDegrees;

    // The angle between the directions the two lights come from.
    public static float DegreesApart(in FrameLighting first, in FrameLighting second) =>
        MathHelper.RadiansToDegrees(MathF.Acos(Math.Clamp(
            Vector3.Dot(SurfaceLight.Direction(first).Normalized(), SurfaceLight.Direction(second).Normalized()), -1f, 1f)));

    // The largest change of the light on any face from one entry to the next, the last to the first included.
    public static float LargestStep(FrameLighting[] day)
    {
        float largest = 0f;
        for (int i = 0; i < day.Length; i++)
        {
            foreach (Vector3 face in Faces)
            {
                largest = MathF.Max(largest, (SurfaceLight.World(day[i], face) - SurfaceLight.World(day[(i + 1) % day.Length], face)).Length);
            }
        }

        return largest;
    }

    // The colour of all the light there is, without its brightness.
    private static Vector3 Hue(in FrameLighting light)
    {
        Vector3 sum = light.AmbientSky.Xyz
            + (light.SunDirection.W * light.SunColor.Xyz)
            + (light.MoonDirection.W * light.MoonColor.Xyz);
        return sum / MathF.Max(sum.X + sum.Y + sum.Z, 1e-6f);
    }
}
