using OpenTK.Mathematics;

namespace Dream.Rendering.SkillEffects;

// The colours of the looks, each at its peak.
internal static class SkillColours
{
    public static readonly Vector3 Steel = new(0.85f, 0.88f, 0.90f);
    public static readonly Vector3 Dawn = new(0.90f, 0.62f, 0.34f);
    public static readonly Vector3 Star = new(0.90f, 0.43f, 0.13f);
    public static readonly Vector3 Frost = new(0.50f, 0.70f, 0.90f);
    public static readonly Vector3 BloodGold = new(0.78f, 0.35f, 0.15f);
    public static readonly Vector3 EarthByDay = new(0.89f, 0.81f, 0.72f);
    public static readonly Vector3 EarthByNight = new(0.33f, 0.30f, 0.27f);   // particles are not lit

    public static Vector3 Earth(float night) => (EarthByDay * (1f - night)) + (EarthByNight * night);

    public static float EarthCover(float night) => 0.55f + ((0.34f - 0.55f) * night);
}
