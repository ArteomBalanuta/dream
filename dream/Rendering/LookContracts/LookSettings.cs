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
    public static LookSettings Full => throw new NotImplementedException();

    // The values of this frame. Full until something is published on this thread.
    public static LookSettings Current => throw new NotImplementedException();

    public static LookSettings Create(float shake, float flashes, float brightness, LookPass off, bool still) =>
        throw new NotImplementedException();

    // Called by Game once per frame, before the scene updates. Tests may call it; Reset puts Full back.
    public static void Publish(in LookSettings settings) => throw new NotImplementedException();

    public static void Reset() => throw new NotImplementedException();

    public float Shake => throw new NotImplementedException();       // 0..1; 0 when Still
    public float Flashes => throw new NotImplementedException();     // 0..1
    public float Brightness => throw new NotImplementedException();  // -1..+1; 0 is the picture as it was designed
    public LookPass Off => throw new NotImplementedException();
    public bool Still => throw new NotImplementedException();

    public bool IsOn(LookPass pass) => throw new NotImplementedException();   // (Off & pass) == 0
}
