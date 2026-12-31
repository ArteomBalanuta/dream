using Dream.Rendering.Contracts;
using OpenTK.Mathematics;

namespace Dream.Tests.Acceptance.Motion.Gaits;

// The measures of this folder. Each returns what is wrong, with the value, the limit and the case; an empty list passes.

/// <summary>Sliding, floating and sinking of feet on flat ground at y = 0.</summary>
internal static class Ground
{
    /// <summary>The ledger's limit: a planted foot slides less than this share of the ground covered.</summary>
    public const float SlideLimit = .08f;

    // A foot held still this long is planted: a swinging foot passes through rest, it does not stay there.
    private const float HeldSeconds = .1f;

    /// <summary>Every stance of each foot on its own, never an average; a foot without a stance is a fault.</summary>
    public static List<string> Slides(IReadOnlyList<Figure> frames, string what)
    {
        List<string> faults = [];
        foreach (bool left in new[] { true, false })
        {
            List<Feet.Stance> stances = Feet.Stances(frames, left);
            if (stances.Count == 0) faults.Add($"{what}: the {Name(left)} foot never stands on the ground");
            faults.AddRange(stances.Where(s => !(s.Share < SlideLimit)).Select(s =>
                $"{what}: the {Name(left)} foot slid {s.Share:P1} of the ground in frames {s.First} to {s.Last}, limit {SlideLimit:P0}"));
        }

        return faults;
    }

    /// <summary>
    /// Each foot comes down, and a foot that stays still on the ground plane for a tenth of a second is, in the middle
    /// of that time, at most a pixel up. <paramref name="still"/> is the speed over the ground below which it is still.
    /// </summary>
    public static List<string> Floats(IReadOnlyList<Figure> frames, float seconds, float still, string what)
    {
        List<string> faults = [];
        int held = (int)MathF.Ceiling(HeldSeconds / seconds);
        foreach (bool left in new[] { true, false })
        {
            float least = frames.Min(f => Feet.Lowest(f, left));
            if (least > Figure.Pixel)
                faults.Add($"{what}: the {Name(left)} foot never comes down; least height {Px(least)}, limit 1 px");
            int first = 1;
            for (int i = 1; i <= frames.Count; i++)
            {
                if (i < frames.Count && Feet.Slide(frames[i - 1], frames[i], left) < still * seconds) continue;
                if (i - first >= held)
                {
                    float[] heights = [.. Enumerable.Range(first, i - first).Select(n => Feet.Lowest(frames[n], left)).Order()];
                    float middle = heights[heights.Length / 2];
                    if (middle > Figure.Pixel)
                        faults.Add($"{what}: the {Name(left)} foot is planted {Px(middle)} above the ground in frames {first} to {i - 1}, limit 1 px");
                }

                first = i + 1;
            }
        }

        return faults;
    }

    /// <summary>No sole point more than a pixel below the ground, in any frame.</summary>
    public static List<string> Sinks(IReadOnlyList<Figure> frames, string what) => Worst(frames, what, floats: false);

    /// <summary>Both feet on the ground in every frame, as in an idle, a stance or a finished landing.</summary>
    public static List<string> Rests(IReadOnlyList<Figure> frames, string what) => Worst(frames, what, floats: true);

    /// <summary>One foot at least on the ground in every frame, as in an action that may step.</summary>
    public static List<string> Supported(IReadOnlyList<Figure> frames, string what)
    {
        float[] heights = [.. frames.Select(f => MathF.Min(Feet.Lowest(f, true), Feet.Lowest(f, false)))];
        float most = heights.Max();
        return most <= Figure.Pixel ? [] :
            [$"{what}: both feet are up, {Px(most)} in frame {Array.IndexOf(heights, most)}, limit 1 px"];
    }

    private static List<string> Worst(IReadOnlyList<Figure> frames, string what, bool floats)
    {
        List<string> faults = [];
        float sign = floats ? 1f : -1f;
        foreach (bool left in new[] { true, false })
        {
            float[] off = [.. frames.Select(f => sign * Feet.Lowest(f, left))];
            float most = off.Max();
            if (most > Figure.Pixel)
                faults.Add($"{what}: the {Name(left)} foot is {Px(most)} {(floats ? "above" : "below")} the ground in frame {Array.IndexOf(off, most)}, limit 1 px");
        }

        return faults;
    }

    private static string Name(bool left) => left ? "left" : "right";

    private static string Px(float height) => $"{height / Figure.Pixel:0.0} px";
}

/// <summary>One cycle of a gait and how far two of them are apart, whatever their speed or starting phase.</summary>
internal sealed class Cycle
{
    public const float Seconds = 1f / 240f;

    // Fine enough that the same clip at two playback rates lands within a pixel of itself.
    private const int Samples = 128;

    private static readonly string[] Joints =
    [
        HumanJoints.Pelvis, HumanJoints.Spine2, HumanJoints.HandL, HumanJoints.HandR, HumanJoints.ShinL, HumanJoints.ShinR,
        HumanJoints.FootL, HumanJoints.FootR, HumanJoints.ToeL, HumanJoints.ToeR,
    ];

    private readonly Vector3[][] _poses;

    private Cycle(Vector3[][] poses) => _poses = poses;

    /// <summary>
    /// The cycle the frames repeat, between a quarter of a second and half their length; null when the figure's points
    /// never come back to within 2 px of themselves, or when its feet do not move in it.
    /// </summary>
    public static Cycle? Of(IReadOnlyList<Figure> frames, float seconds = Seconds)
    {
        Vector3[][] points = [.. frames.Select(Points)];
        int shortest = (int)MathF.Round(.25f / seconds), longest = points.Length / 2;
        if (longest <= shortest) return null;
        float[] apart = new float[longest + 1];
        for (int lag = shortest; lag <= longest; lag++)
        {
            for (int i = 0; i + lag < points.Length; i++) apart[lag] = MathF.Max(apart[lag], Farthest(points[i], points[i + lag]));
        }

        float best = apart.Skip(shortest).Min();
        if (best >= Figure.Visible) return null;

        // The first return that is as good as any: a multiple of the cycle returns as well.
        int period = shortest;
        while (apart[period] > best + (.5f * Figure.Pixel)) period++;
        while (period < longest && apart[period + 1] < apart[period]) period++;

        Vector3[][] poses = new Vector3[Samples][];
        for (int s = 0; s < Samples; s++)
        {
            float at = (float)period * s / Samples;
            int i = (int)at;
            poses[s] = [.. points[i].Zip(points[i + 1], (a, b) => Vector3.Lerp(a, b, at - i))];
        }

        bool steps = Enumerable.Range(6, 4).Any(joint => poses.Any(p => (p[joint] - poses[0][joint]).Length >= Figure.Visible));
        return steps ? new Cycle(poses) : null;
    }

    /// <summary>The same cycle played backwards.</summary>
    public Cycle Reversed() => new([.. _poses.Reverse()]);

    /// <summary>The farthest any point is from its counterpart, at the start that matches the two best.</summary>
    public float Apart(Cycle other)
    {
        float least = float.PositiveInfinity;
        for (int shift = 0; shift < Samples; shift++)
        {
            float most = 0f;
            for (int i = 0; i < Samples && most < least; i++) most = MathF.Max(most, Farthest(_poses[i], other._poses[(i + shift) % Samples]));
            least = MathF.Min(least, most);
        }

        return least;
    }

    private static Vector3[] Points(Figure figure) => [.. Joints.Select(j => figure.At(j) - figure.Model.Row3.Xyz)];

    private static float Farthest(Vector3[] a, Vector3[] b)
    {
        float most = 0f;
        for (int i = 0; i < a.Length; i++) most = MathF.Max(most, (a[i] - b[i]).LengthSquared);
        return MathF.Sqrt(most);
    }
}

/// <summary>Step sounds against landings, by frame number.</summary>
internal static class Landings
{
    /// <summary>
    /// One sound from the frame a foot comes within a pixel of the ground to the frame it is down, both included, and
    /// no other sound between the first and the last landing.
    /// </summary>
    public static List<string> Faults(IReadOnlyList<Feet.Stance> stances, IReadOnlyList<int> sounds, string what)
    {
        List<string> faults = [];
        if (new[] { true, false }.Any(left => stances.Count(s => s.Left == left) < 2))
            return [$"{what}: fewer than two landings of each foot were seen"];
        foreach (Feet.Stance stance in stances)
        {
            int heard = sounds.Count(frame => frame >= stance.Lands && frame <= stance.First);
            if (heard != 1)
                faults.Add($"{what}: {heard} step sounds for the {(stance.Left ? "left" : "right")} foot's landing in frames {stance.Lands} to {stance.First}, 1 wanted");
        }

        int from = stances.Min(s => s.Lands), to = stances.Max(s => s.First);
        faults.AddRange(sounds.Where(f => f >= from && f <= to && !stances.Any(s => f >= s.Lands && f <= s.First))
            .Select(f => $"{what}: a step sound in frame {f}, in which no foot lands"));
        return faults;
    }
}
