using Dream.Rendering.Contracts;
using OpenTK.Mathematics;

namespace Dream.Tests.Acceptance.Motion.Changes;

/// <summary>What the tests of changes between movement states measure on drawn figures.</summary>
internal static class ChangeMeasures
{
    /// <summary>R136: no joint turns by more than this in one 60 Hz frame because of a clip change.</summary>
    public const float MostAddedTurn = 12f;

    /// <summary>A turn that moves the end of a lever of one model unit by the 2 px of REQ-4 (.05 units), in degrees.</summary>
    public const float VisibleTurn = 3f;

    /// <summary>
    /// A first frame this near to the new pose, as a share of the way from the old one, is a cut. The shortest blend
    /// of the clip contract (.06 s) still has .8 of the way to go after one frame of 60 Hz, and a cut has none.
    /// </summary>
    public const float LeastLeftToGo = .25f;

    /// <summary>Joints that a clip turns. The cloth joints are left to the cloth.</summary>
    public static readonly int[] Body = Joints(name =>
        !name.StartsWith("cloak", StringComparison.Ordinal) && !name.StartsWith("skirt", StringComparison.Ordinal)
        && !name.StartsWith("wing", StringComparison.Ordinal));

    /// <summary>Pelvis, trunk, head and arms: what no lock of a foot to the ground turns.</summary>
    public static readonly int[] Upper =
    [
        .. new[]
        {
            HumanJoints.Pelvis, HumanJoints.Spine1, HumanJoints.Spine2, HumanJoints.Neck, HumanJoints.Head,
            HumanJoints.ClavicleL, HumanJoints.UpperarmL, HumanJoints.ForearmL, HumanJoints.HandL,
            HumanJoints.ClavicleR, HumanJoints.UpperarmR, HumanJoints.ForearmR, HumanJoints.HandR,
        }.Select(Figure.Index),
    ];

    private static int[] Joints(Func<string, bool> wanted) =>
        [.. Enumerable.Range(0, HumanJoints.Count).Where(i => wanted(HumanJoints.Names[i]))];

    /// <summary>The turn of each joint of the rig between two frames, in degrees.</summary>
    public static float[] Turns(Figure before, Figure after) =>
        [.. Enumerable.Range(0, HumanJoints.Count).Select(j => Figure.Degrees(before, after, j))];

    /// <summary>The joint of the body that differs most between two figures, and by how much.</summary>
    public static (int Joint, float Degrees) Farthest(Figure a, Figure b) =>
        Body.Select(j => (Joint: j, Degrees: Figure.Degrees(a, b, j))).MaxBy(x => x.Degrees);

    /// <summary>
    /// The most that a change adds to the turn of one joint in one frame: the turn during the change, less the larger
    /// of the turns of the two states running alone.
    /// </summary>
    public static (int Joint, float Degrees) Added(float[] change, float[] first, float[] second) =>
        Body.Select(j => (Joint: j, Degrees: change[j] - MathF.Max(first[j], second[j]))).MaxBy(x => x.Degrees);

    /// <summary>
    /// How much of the way from the old state to the new one is left in the first frame of a change, in the joint where
    /// the two are farthest apart. Null when they are too near to tell a blend from a cut.
    /// </summary>
    public static float? LeftToGo(Figure oldGoesOn, Figure newAlone, Figure drawn)
    {
        (int joint, float apart) = Farthest(oldGoesOn, newAlone);
        return apart > MostAddedTurn ? Figure.Degrees(drawn, newAlone, joint) / apart : null;
    }

    /// <summary>The soles of both feet as seen from the figure's own origin.</summary>
    public static Vector3[] Stance(Figure figure) =>
        [.. Feet.Sole(figure, left: true).Concat(Feet.Sole(figure, left: false)).Select(p => p - figure.Model.Row3.Xyz)];

    /// <summary>
    /// How far a figure is from one that rests: the soles (world units) and the joints (degrees), each against the
    /// frame of the rest that is nearest, so that breathing and its phase do not count.
    /// </summary>
    public static (float Sole, float Turn) FromRest(Figure figure, IReadOnlyList<Figure> rest)
    {
        Vector3[] stance = Stance(figure);
        float sole = rest.Min(r => Stance(r).Zip(stance, (a, b) => (a - b).Length).Max());
        float turn = rest.Min(r => Farthest(r, figure).Degrees);
        return (sole, turn);
    }

    /// <summary>
    /// Whether a figure shows something that no blend of two of the given frames shows: the least, over all pairs and
    /// weights, of the largest difference in the named joints. A difference of the pelvis height of 2 px counts as one
    /// visible turn. 0 means a blend draws the same.
    /// </summary>
    public static float Beyond(Figure figure, IReadOnlyList<(Figure From, Figure To)> blends, int[] joints)
    {
        int pelvis = Figure.Index(HumanJoints.Pelvis);
        Quaternion[] own = [.. joints.Select(figure.Turn)];
        float height = Height(figure, pelvis);
        float best = float.PositiveInfinity;
        foreach ((Figure from, Figure to) in blends)
        {
            Quaternion[] a = [.. joints.Select(from.Turn)], b = [.. joints.Select(to.Turn)];
            float low = Height(from, pelvis), high = Height(to, pelvis);
            for (int step = 0; step <= 50; step++)
            {
                float weight = step / 50f;
                float worst = MathF.Abs(height - MathHelper.Lerp(low, high, weight)) / Figure.Visible * VisibleTurn;
                for (int j = 0; j < joints.Length && worst < best; j++)
                {
                    worst = MathF.Max(worst, Angle(own[j], Quaternion.Slerp(a[j], b[j], weight)));
                }

                best = MathF.Min(best, worst);
            }
        }

        return best;
    }

    /// <summary>The height to which a foot rises above the ground in these frames.</summary>
    public static float HighestStep(IEnumerable<Figure> frames) =>
        frames.Max(f => MathF.Max(Feet.Lowest(f, left: true), Feet.Lowest(f, left: false)));

    /// <summary>Which way the figure's model faces, flat.</summary>
    public static Vector3 ModelForward(Figure figure) => Flat(Vector3.TransformNormal(Vector3.UnitZ, figure.Model));

    /// <summary>Which way the head faces, flat.</summary>
    public static Vector3 HeadForward(Figure figure) =>
        Flat(Vector3.TransformNormal(Vector3.UnitZ, figure.Joints[Figure.Index(HumanJoints.Head)] * figure.Model));

    /// <summary>
    /// Why a figure does not stand and face where the facts of its frame say, or null when it does: its origin within
    /// 1 px of the point below the body, its model within 1 degree of the facing.
    /// </summary>
    public static string? Lags(Figure figure, Vector3 bodyCentre, Vector3 facing)
    {
        Vector3 ground = bodyCentre - new Vector3(0f, Walker.BodyCentre, 0f);
        float off = (figure.Model.Row3.Xyz - ground).Length;
        if (off > Figure.Pixel) return $"it stands {off:0.###} world units from {ground}, limit {Figure.Pixel:0.###}";
        float turned = MathHelper.RadiansToDegrees(MathF.Acos(Math.Clamp(Vector3.Dot(ModelForward(figure), Flat(facing)), -1f, 1f)));
        return turned > 1f ? $"its model faces {turned:0.#} degrees beside the facing, limit 1" : null;
    }

    private static Vector3 Flat(Vector3 v) => new Vector3(v.X, 0f, v.Z).Normalized();

    private static float Height(Figure figure, int pelvis) => figure.At(HumanJoints.Names[pelvis]).Y - figure.Model.Row3.Y;

    private static float Angle(Quaternion a, Quaternion b)
    {
        Quaternion step = a.Inverted() * b;
        return MathHelper.RadiansToDegrees(2f * MathF.Atan2(step.Xyz.Length, MathF.Abs(step.W)));
    }
}
