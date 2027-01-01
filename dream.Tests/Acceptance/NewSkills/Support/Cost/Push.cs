using Xunit;

namespace Dream.Tests.Acceptance.NewSkills.Support.Cost;

// What the frame-by-frame movement of the picture says about a push. Plain numbers, one frame per tick.
internal static class Push
{
    // A movement of this many pixels is a push, at 640 pixels of height: below the 6.5 of 1080 that world-look allows as
    // the most (3.8 here), and above what still patches show. Own reading, lenient.
    public const float Pixels = 0.6f;

    // "Short" (specification 4.5): over within half a second, 32 ticks.
    public const int LongestTicks = 32;

    // "On impact": from just before the impact mark to a quarter second after it, for what the line between server and
    // scene takes. Own reading, lenient.
    private const int Early = 8;
    private const int Late = 16;

    public static float Most(IReadOnlyList<float> shift) => shift.Count == 0 ? 0f : shift.Max();

    // Null when the picture was pushed on the impact, not before it, and no longer than half a second.
    public static string? Fault(IReadOnlyList<float> shift, int start, int impactTick)
    {
        int impact = start + impactTick;
        List<int> moved = [.. Enumerable.Range(0, shift.Count).Where(i => shift[i] >= Pixels)];
        if (moved.Any(i => i >= start && i < impact - Early))
        {
            return $"the picture moved {impact - moved.First(i => i >= start)} ticks before the impact";
        }

        int first = moved.FirstOrDefault(i => i >= impact - Early && i <= impact + Late, -1);
        if (first < 0)
        {
            return $"no push at the impact: the picture moved {Most(shift):0.00} pixels at most, a push is {Pixels}";
        }

        int last = moved[^1];
        return last - first > LongestTicks ? $"the picture still moved {last - first} ticks after the push began" : null;
    }

    // The judge accepts a short push on the impact and refuses none, an early one and one that goes on.
    public static void CheckMeasure(string id)
    {
        static float[] Series(params (int From, int To)[] pushes)
        {
            float[] shift = new float[120];
            foreach ((int from, int to) in pushes)
            {
                Array.Fill(shift, 2f, from, to - from);
            }

            return shift;
        }

        Assert.Null(Fault(Series((50, 62)), 0, 50));
        Assert.True(Fault(Series(), 0, 50) != null, $"{id}: the judge passed a picture that never moved");
        Assert.True(Fault(Series((10, 20), (50, 60)), 0, 50) != null, $"{id}: the judge passed a push before the impact");
        Assert.True(Fault(Series((50, 100)), 0, 50) != null, $"{id}: the judge passed a push of most of a second");
    }
}
