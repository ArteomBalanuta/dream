using OpenTK.Mathematics;

namespace Dream.Rendering.Look;

// The hour of the day, read back from the direction of the frame's sun.
public static class SkyHour
{
    // [0, 1): 0 is midnight, 0.5 noon. A zero or not finite direction reads as noon.
    public static float TimeOfDay01(Vector3 sunDirection) => throw new NotImplementedException();
}
