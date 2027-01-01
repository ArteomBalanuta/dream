using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Moments;

// What one frame shows around a place: particle instances, point lights nobody carries, and the brightness of the picture.
internal readonly record struct Sample(int Particles, int Lights, float Luma);

// Finds the times something stood out from the frames before it. An effect that shows "once" is one burst that ends.
internal static class Bursts
{
    // Own reading: a flash that comes back within half a second (15 frames of 1/30 s) is still the same effect.
    public const int Gap = 15;

    // Own reading: a rise of the mean brightness of the picture around the place by 0.02 of the full range is light.
    public const float LumaRise = 0.02f;

    public static List<(int Start, int Length)> Of(IReadOnlyList<bool> lit, int gap = Gap)
    {
        List<(int Start, int Length)> bursts = [];
        for (int i = 0; i < lit.Count; i++)
        {
            if (!lit[i])
            {
                continue;
            }

            if (bursts.Count > 0 && i - (bursts[^1].Start + bursts[^1].Length) <= gap)
            {
                bursts[^1] = (bursts[^1].Start, i + 1 - bursts[^1].Start);
            }
            else
            {
                bursts.Add((i, 1));
            }
        }

        return bursts;
    }

    // Frames with at least this many particles more than the baseline ever had.
    public static List<bool> Particles(IReadOnlyList<Sample> frames, IReadOnlyList<Sample> baseline, int more)
    {
        int most = baseline.Max(s => s.Particles);
        return [.. frames.Select(s => s.Particles >= most + more)];
    }

    // Frames with a light that was not there, or a brighter picture; either one counts as light.
    public static List<bool> Light(IReadOnlyList<Sample> frames, IReadOnlyList<Sample> baseline)
    {
        int lights = baseline.Max(s => s.Lights);
        float luma = baseline.Max(s => s.Luma);
        return [.. frames.Select(s => s.Lights > lights || s.Luma > luma + LumaRise)];
    }

    // What is wrong with these frames as one effect; null when nothing is.
    public static string? Once(IReadOnlyList<bool> lit)
    {
        List<(int Start, int Length)> bursts = Of(lit);
        if (bursts.Count != 1)
        {
            return $"{bursts.Count} bursts in {lit.Count} frames";
        }

        return bursts[0].Start + bursts[0].Length + Gap > lit.Count ? $"one burst that had not ended after {lit.Count} frames" : null;
    }

    // The measures accept a made-up effect of particles and one of light, and refuse none, two and an endless one.
    public static void ProveOnce(string id, int more)
    {
        List<Sample> Made(params (int From, int To)[] spans) =>
        [
            .. Enumerable.Range(0, 200).Select(i => spans.Any(s => i >= s.From && i < s.To)
                ? new Sample(more, 1, LumaRise * 2f)
                : new Sample(0, 0, 0f))
        ];

        List<Sample> before = Made();
        foreach (Func<List<Sample>, List<bool>> lit in new Func<List<Sample>, List<bool>>[]
            { frames => Particles(frames, before, more), frames => Light(frames, before) })
        {
            Assert.True(Once(lit(Made((3, 40)))) == null, $"{id}: the measure refuses a good example");
            Assert.True(Once(lit(Made())) != null, $"{id}: the measure accepts no effect at all");
            Assert.True(Once(lit(Made((3, 20), (90, 110)))) != null, $"{id}: the measure accepts an effect that plays twice");
            Assert.True(Once(lit(Made((3, 200)))) != null, $"{id}: the measure accepts an effect that never ends");
        }
    }

    // Nothing stands out from the last two seconds of the same frames.
    public static void AssertQuiet(string id, string when, IReadOnlyList<Sample> frames, int more)
    {
        List<Sample> settled = [.. frames.TakeLast(60)];
        List<(int Start, int Length)> particles = Of(Particles(frames, settled, more));
        List<(int Start, int Length)> light = Of(Light(frames, settled));
        Assert.True(
            particles.Count == 0 && light.Count == 0,
            $"{id}: looked for no effect {when}; measured {particles.Count} bursts of particles and {light.Count} of light in {frames.Count} frames " +
            $"(particles {frames.Min(s => s.Particles)} to {frames.Max(s => s.Particles)}, lights up to {frames.Max(s => s.Lights)})");
    }
}
