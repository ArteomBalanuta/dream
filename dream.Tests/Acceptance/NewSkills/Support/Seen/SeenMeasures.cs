using OpenTK.Mathematics;

namespace Dream.Tests.Acceptance.NewSkills.Support.Seen;

// A rectangle of a picture in pixels, both ends included.
internal readonly record struct Box(int Left, int Top, int Right, int Bottom)
{
    public bool Holds(int x, int y) => x >= Left && x <= Right && y >= Top && y <= Bottom;
}

// Measures on what a second client shows, as functions of plain data.
internal static class SeenMeasures
{
    // A channel that moves by this much is a changed pixel. Own reading: about 15 of 255.
    private const float PixelStep = 0.06f;

    // How many pixels beyond the noise of an idle picture something has to change to count. Own reading.
    private const int LeastPixels = 40;

    // Pose distances below this are the same pose. Own reading: 2 cm, or about one degree.
    public const float SamePose = 0.02f;

    // Every pixel that differs between two pictures of the same size.
    public static List<(int X, int Y)> Differences(Shot a, Shot b)
    {
        List<(int X, int Y)> changed = [];
        for (int y = 0; y < a.Height; y++)
        {
            for (int x = 0; x < a.Width; x++)
            {
                Vector3 difference = a[x, y] - b[x, y];
                if (MathF.Max(MathF.Abs(difference.X), MathF.Max(MathF.Abs(difference.Y), MathF.Abs(difference.Z))) > PixelStep)
                {
                    changed.Add((x, y));
                }
            }
        }

        return changed;
    }

    // The pixels that move by themselves: flames flicker and figures breathe. Told from pictures of the same scene.
    public static HashSet<(int X, int Y)> Unsteady(IReadOnlyList<Shot> idle) => [.. idle.Skip(1).SelectMany(shot => Differences(idle[0], shot))];

    // How many counted pixels differ between two pictures, leaving out those that move by themselves.
    public static int Beyond(Shot a, Shot b, IReadOnlySet<(int X, int Y)> unsteady, Func<int, int, bool> counts) =>
        Differences(a, b).Count(p => counts(p.X, p.Y) && !unsteady.Contains(p));

    public static int Changed(Shot a, Shot b, Func<int, int, bool> counts) => Differences(a, b).Count(p => counts(p.X, p.Y));

    // Twice the noise and a little more.
    public static bool Stands(int changed, int noise) => changed > (2 * noise) + LeastPixels;

    // How far a pose is from the nearest of these.
    public static float FromNearest(float[] pose, IReadOnlyList<float[]> others)
    {
        float nearest = float.PositiveInfinity;
        foreach (float[] other in others)
        {
            float far = 0f;
            for (int i = 0; i < pose.Length && i < other.Length; i++)
            {
                far = MathF.Max(far, MathF.Abs(pose[i] - other[i]));
            }

            nearest = MathF.Min(nearest, far);
        }

        return nearest;
    }

    // Distances from standing, frame by frame, from the moment a cast was cut. Null when the figure goes back to standing
    // over at least three frames: two or more in between, then none. Otherwise what is wrong.
    public static string? BlendsOut(IReadOnlyList<float> fromStanding)
    {
        float peak = fromStanding.Count > 0 ? fromStanding.Max() : 0f;
        if (peak <= SamePose)
        {
            return "the figure was never away from standing";
        }

        if (fromStanding[^1] > SamePose)
        {
            return $"after {fromStanding.Count} frames the figure was still {fromStanding[^1]:0.00} from standing";
        }

        int lastHigh = 0;
        for (int i = 0; i < fromStanding.Count; i++)
        {
            if (fromStanding[i] >= 0.9f * peak)
            {
                lastHigh = i;
            }
        }

        int between = fromStanding.Skip(lastHigh + 1).Count(d => d > SamePose);
        return between >= 2 ? null : $"the figure jumped to standing, with {between} frame(s) in between";
    }

    // The name of a clip says which skill it is for, or the table's row of the skill names it.
    public static bool IsClipOf(string clip, string skillKey, IReadOnlyCollection<string> rowNames)
    {
        // The word of the key that no other skill's key has.
        string stem = skillKey.Split('.')[^1] switch
        {
            "ground-slam" => "ground",
            "leap-slam" => "leap",
            "dash-strike" => "dash",
            "falling-star" => "star",
            "frost-nova" => "nova",
            "war-cry" => "cry",
            string word => word
        };
        return clip.Contains(stem, StringComparison.OrdinalIgnoreCase) || rowNames.Contains(clip);
    }
}
