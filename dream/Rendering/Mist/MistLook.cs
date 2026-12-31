namespace Dream.Rendering.Mist;

// How the mist looks at a moment of the day.
public static class MistLook
{
    public const float NightEdgeLoudness = 0.80f;
    public const float DayEdgeLoudness = 0.40f;

    // How loud the smoke beyond the map edge is, from daylight 0 (night) to 1 (day).
    public static float EdgeLoudness(float daylight) => throw new NotImplementedException();
}
