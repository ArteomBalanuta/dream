using Dream.Rendering.Contracts;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.Motion.Swings;

/// <summary>What the drawn frames of an action show. Lengths are world units.</summary>
internal static class SwingMeasures
{
    public static readonly string[] Legs =
    [
        HumanJoints.ThighL, HumanJoints.ShinL, HumanJoints.FootL, HumanJoints.ToeL,
        HumanJoints.ThighR, HumanJoints.ShinR, HumanJoints.FootR, HumanJoints.ToeR,
    ];

    public static readonly string[] Arms = [HumanJoints.ForearmL, HumanJoints.HandL, HumanJoints.ForearmR, HumanJoints.HandR];

    public static readonly string[] Hips = [HumanJoints.Pelvis, .. Legs];

    /// <summary>The farthest one of the joints is apart in the same frame of two runs.</summary>
    public static float Apart(IReadOnlyList<Figure> one, IReadOnlyList<Figure> other, string[] joints)
    {
        Assert.NotEmpty(one);
        Assert.Equal(one.Count, other.Count);
        return one.Zip(other).Max(f => joints.Max(j => (f.First.At(j) - f.Second.At(j)).Length));
    }

    /// <summary>The farthest one of the joints gets from where it was in the first frame, against the body.</summary>
    public static float Moves(IReadOnlyList<Figure> frames, string[] joints) =>
        frames.Max(f => joints.Max(j => (f.At(j) - f.Model.Row3.Xyz - (frames[0].At(j) - frames[0].Model.Row3.Xyz)).Length));

    /// <summary>Where a grip is in each frame, against the point the body stands on.</summary>
    public static List<Vector3> Hand(IReadOnlyList<Figure> frames, bool left) =>
        [.. frames.Select(f => f.Socket(left ? HumanJoints.GripL : HumanJoints.GripR).Row3.Xyz - f.Model.Row3.Xyz)];

    /// <summary>
    /// The shape of a swing along its fastest step, which ends in the frame <c>Peak</c>: how far behind its start the
    /// hand went before, and how far beyond that frame it ran after. The first point is the pose before the swing.
    /// </summary>
    public static (int Peak, float Step, float Back, float Past) Strike(IReadOnlyList<Vector3> path)
    {
        Assert.True(path.Count > 1, "no frame of a swing");
        int peak = Enumerable.Range(1, path.Count - 1).MaxBy(i => (path[i] - path[i - 1]).Length);
        float step = (path[peak] - path[peak - 1]).Length;
        if (step <= 0f) return (peak, 0f, 0f, 0f);

        Vector3 along = (path[peak] - path[peak - 1]) / step;
        float back = path.Take(peak).Max(p => Vector3.Dot(path[0] - p, along));
        float past = path.Skip(peak).Max(p => Vector3.Dot(p - path[peak], along));
        return (peak, step, back, past);
    }

    /// <summary>
    /// How far two paths differ, each taken from its own start so that a stance alone is no difference: the farthest a
    /// point of one is from every point of the other. Timing does not count.
    /// </summary>
    public static float PathsDiffer(IReadOnlyList<Vector3> one, IReadOnlyList<Vector3> other)
    {
        Assert.NotEmpty(one);
        Assert.NotEmpty(other);
        float Off(IReadOnlyList<Vector3> a, IReadOnlyList<Vector3> b) =>
            a.Max(p => b.Min(q => (p - a[0] - (q - b[0])).Length));
        return MathF.Max(Off(one, other), Off(other, one));
    }

    /// <summary>The longest step between two frames and the whole way of the path.</summary>
    public static (float Step, float Way) Travel(IReadOnlyList<Vector3> path)
    {
        Assert.True(path.Count > 1, "no two frames to move between");
        float[] steps = [.. path.Skip(1).Zip(path, (now, before) => (now - before).Length)];
        return (steps.Max(), steps.Sum());
    }

    /// <summary>The attack clips the frames report, in the order they first show.</summary>
    public static string[] Attacks(IEnumerable<Figure> frames) =>
    [
        .. frames.SelectMany(f => new[] { f.Report.UpperClip, f.Report.Clip })
            .OfType<string>().Where(c => c.StartsWith("attack-", StringComparison.Ordinal)).Distinct(),
    ];
}
