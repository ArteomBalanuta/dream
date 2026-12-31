using Dream.Rendering.Sky;
using OpenTK.Mathematics;

namespace Dream.Rendering.Look;

// The hour of the day, read back from the direction of the frame's sun.
public static class SkyHour
{
    private static readonly Vector3 Noon = SkyModel.SunDirectionAt(0.5f);
    private static readonly Vector3 Sunrise = SkyModel.SunDirectionAt(0.25f);

    // [0, 1): 0 is midnight, 0.5 noon. A zero or not finite direction reads as noon.
    public static float TimeOfDay01(Vector3 sunDirection)
    {
        // The direction itself is checked: atan2 of two infinities is a finite number.
        if (!float.IsFinite(sunDirection.X) || !float.IsFinite(sunDirection.Y) || !float.IsFinite(sunDirection.Z))
        {
            return 0.5f;
        }

        // The sun goes round a circle through its noon and its sunrise, so the angle on that circle is the hour.
        float angle = MathF.Atan2(Vector3.Dot(sunDirection, Sunrise), Vector3.Dot(sunDirection, Noon));
        float time = 0.5f - (angle / MathHelper.TwoPi);
        return time >= 1f ? 0f : time;
    }
}
