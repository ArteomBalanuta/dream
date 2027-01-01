namespace Dream.Rendering.LookContracts;

// What can be switched off. A pass that is off does not run at all.
[Flags]
public enum LookPass : byte
{
    None = 0,
    AmbientLife = 1,   // dust, leaves, drifting embers, wisps
    WarMist = 2,       // the mist of the default camera
    Shadows = 4,       // the shadow maps of sun, moon and fires
    Bloom = 8,         // the glow of bright light
    EdgeSmoke = 16     // the violet smoke beyond the map edge
}

// The player's choices for this frame, ready to use. Render thread only.
// default(LookSettings) is not Full: its shake and flashes are 0. Take Full or Current.
public readonly record struct LookSettings
{
    private const LookPass AllPasses =
        LookPass.AmbientLife | LookPass.WarMist | LookPass.Shadows | LookPass.Bloom | LookPass.EdgeSmoke;

    // Null reads as Full. An initialiser would run on one thread only.
    [ThreadStatic]
    private static LookSettings? _published;

    private LookSettings(float shake, float flashes, float brightness, LookPass off, bool still)
    {
        Shake = shake;
        Flashes = flashes;
        Brightness = brightness;
        Off = off;
        Still = still;
    }

    public static LookSettings Full => new(1f, 1f, 0f, LookPass.None, false);

    // The values of this frame. Full until something is published on this thread.
    public static LookSettings Current => _published ?? Full;

    public static LookSettings Create(float shake, float flashes, float brightness, LookPass off, bool still) =>
        new(
            still ? 0f : Limit(shake, 0f, 1f, 1f),
            Limit(flashes, 0f, 1f, 1f),
            Limit(brightness, -1f, 1f, 0f),
            off & AllPasses,
            still);

    // Called by Game once per frame, before the scene updates. Tests may call it; Reset puts Full back.
    public static void Publish(in LookSettings settings) => _published = settings;

    public static void Reset() => _published = null;

    public float Shake { get; }        // 0..1; 0 when Still
    public float Flashes { get; }      // 0..1
    public float Brightness { get; }   // -1..+1; 0 is the picture as it was designed
    public LookPass Off { get; }
    public bool Still { get; }

    public bool IsOn(LookPass pass) => (Off & pass) == 0;

    private static float Limit(float value, float min, float max, float notFinite) =>
        float.IsFinite(value) ? Math.Clamp(value, min, max) : notFinite;
}
