using Dream.Rendering.Lighting;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills.Support.Cost;

// The lights of a cast that peak within 0.1 s and fade, which D-12 of world-look and D-27 put under 'flashes'.
internal static class Flashes
{
    private const int PeakFrames = 6;

    // A light that is below half its peak this long after it came is a flash and not a glow. Own reading, lenient.
    private const int GoneFrames = 40;

    // A light this near to one of the frame before is the same one; fires wander less than this.
    private const float Same = 1.5f;

    // How many flashes came: lights that were not there before the cast.
    public static int Count(IReadOnlyList<PointLight> before, IReadOnlyList<PointLight[]> frames)
    {
        List<(Vector3 At, List<float> Brightness, int Start)> tracks = [];
        for (int frame = 0; frame < frames.Count; frame++)
        {
            foreach (PointLight light in frames[frame])
            {
                if (before.Any(old => Vector3.Distance(old.Position, light.Position) < Same))
                {
                    continue;
                }

                float brightness = Shot.Luma(light.Color);
                int track = tracks.FindIndex(t => t.Start + t.Brightness.Count == frame && Vector3.Distance(t.At, light.Position) < Same);
                if (track < 0)
                {
                    tracks.Add((light.Position, [brightness], frame));
                }
                else
                {
                    tracks[track].Brightness.Add(brightness);
                    tracks[track] = (light.Position, tracks[track].Brightness, tracks[track].Start);
                }
            }
        }

        return tracks.Count(t =>
        {
            float peak = t.Brightness.Max();
            int at = t.Brightness.IndexOf(peak);
            // Gone, or fallen below half, in time; a light still there when the watching ends has not faded.
            bool faded = t.Brightness.Skip(at).Take(GoneFrames).Any(b => b < peak / 2f)
                || (t.Brightness.Count <= GoneFrames && t.Start + t.Brightness.Count < frames.Count);
            return peak > 0f && at <= PeakFrames && faded;
        });
    }

    // The count sees a light that jumps up and dies, and neither a lamp that stays nor a glow that swells.
    public static void CheckMeasure(string id)
    {
        static IReadOnlyList<PointLight[]> Frames(Func<int, float> brightness) =>
            [.. Enumerable.Range(0, 80).Select(i => brightness(i) > 0f
                ? new[] { new PointLight(Vector3.Zero, 4f, new Vector3(brightness(i))) }
                : [])];

        Assert.True(Count([], Frames(i => i is >= 5 and < 20 ? 2f - ((i - 5) * 0.1f) : 0f)) == 1, $"{id}: the measure missed a flash");
        Assert.True(Count([], Frames(_ => 1f)) == 0, $"{id}: the measure took a steady light for a flash");
        Assert.True(Count([], Frames(i => i < 40 ? i / 40f : 1f - ((i - 40) / 40f))) == 0, $"{id}: the measure took a swelling glow for a flash");
    }
}
