namespace Dream.Rendering.LookContracts;

/// <summary>
/// How much of dawn, noon, dusk and night a moment is, from the time of day alone. The four weights are 0..1 and sum
/// to 1; at any moment at most two neighbours are above 0. Daylight is 0 at night and 1 by day.
/// </summary>
public readonly record struct DayLook(float Dawn, float Noon, float Dusk, float Night, float Daylight)
{
    // Hours. Between two of them one weight hands over to the next by a smoothstep.
    public const float NightEnds = 4f;
    public const float DawnPeak = 6f;
    public const float NoonStarts = 8.5f;
    public const float NoonEnds = 15.5f;
    public const float DuskPeak = 18f;
    public const float NightStarts = 20f;

    // Hours over which daylight rises and falls.
    public const float DaylightStarts = 5.5f;
    public const float DaylightFull = 8.5f;
    public const float DaylightFades = 15.5f;
    public const float DaylightEnds = 18.5f;

    /// <summary>The share of a carried or player-built light that is left in full daylight.</summary>
    public const float FireShareByDay = 0.15f;

    /// <summary>What a carried or player-built light's colour is multiplied by: 1 at night, FireShareByDay by day.</summary>
    public float FireShare => throw new NotImplementedException();

    /// <summary>timeOfDay01: 0 midnight, 0.5 noon, wrapped. A value that is not finite reads as noon, as in the sky.</summary>
    public static DayLook At(float timeOfDay01) => throw new NotImplementedException();
}
