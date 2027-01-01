using OpenTK.Mathematics;

namespace Dream.Tests.Acceptance.NewSkills.Support.Ground;

// What the changed pixels of one cast look like: how many, how much their brightness varies, and how many are garish.
internal readonly record struct ArtStats(int Count, float LumaSpread, float Garish);

// The share of changed pixels at a place, and how far they are from what was there before, at four times after an impact.
internal readonly record struct Trace(float Share, float Strength);

// The bars of the unit, as functions of plain data. All are the author's own reading, and lenient, unless said.
internal static class Measures
{
    // "Not flat or empty, not garish against the shipped effects": a quarter of the smallest shipped effect's pixels, half its
    // spread of brightness, and at most a quarter of the pixels more in garish colours than the most garish shipped one.
    public static string? ArtFault(ArtStats own, IReadOnlyList<ArtStats> shipped)
    {
        int count = shipped.Min(s => s.Count);
        float spread = shipped.Min(s => s.LumaSpread);
        float garish = shipped.Max(s => s.Garish);
        if (own.Count < count / 4)
        {
            return $"changes {own.Count} pixels, under a quarter of the {count} of the smallest shipped effect";
        }

        if (own.LumaSpread < spread / 2f)
        {
            return $"is flat: its brightness varies by {own.LumaSpread:F3}, the flattest shipped effect's by {spread:F3}";
        }

        return own.Garish > garish + 0.25f ? $"is garish: {own.Garish:P0} of its pixels, the shipped effects at most {garish:P0}" : null;
    }

    public static bool Garish(Vector3 rgb)
    {
        float max = MathF.Max(rgb.X, MathF.Max(rgb.Y, rgb.Z));
        float min = MathF.Min(rgb.X, MathF.Min(rgb.Y, rgb.Z));
        return max > 0.9f && (max - min) / max > 0.85f;
    }

    // "Do not cover the fight": at most half of the ground and figures within 6 m is painted over.
    public const float MaxCovered = 0.5f;

    // "Casts light at night": a light of its own, or the ground brighter at two or more places 1.5 m away.
    public static bool LightsGround(int newLights, int brighterPlaces) => newLights > 0 || brighterPlaces >= 2;

    // A hit flash: the body's middle pixel at least a quarter brighter in a frame after the hit (the sparks of a Cleave at the
    // base reach 1.16), and at the end less than half of that rise is left.
    public static bool Flashes(float peakRatio, float endRatio) => peakRatio >= 1.25f && endRatio - 1f < (peakRatio - 1f) / 2f;

    public static float Median(List<float> values)
    {
        values.Sort();
        return values.Count == 0 ? 1f : values[values.Count / 2];
    }

    // "A mark or dust is there, gets weaker and is gone": on 2% of the place soon after; weaker 5 or 10 s after the impact;
    // after 15 s on a tenth of that at most.
    public static string? TraceFault(IReadOnlyList<Trace> at)
    {
        if (at[0].Share < 0.02f)
        {
            return $"nothing lies there after the impact ({at[0].Share:P1} of the place is changed)";
        }

        if (MathF.Min(at[1].Strength, at[2].Strength) > at[0].Strength * 0.9f)
        {
            return $"what lies there does not get weaker (strength {at[0].Strength:F4}, then {at[1].Strength:F4} and {at[2].Strength:F4})";
        }

        return at[3].Share > MathF.Max(at[0].Share * 0.1f, 0.01f)
            ? $"what lies there is not gone after 15 s ({at[0].Share:P1} of the place, then {at[3].Share:P1})"
            : null;
    }
}
