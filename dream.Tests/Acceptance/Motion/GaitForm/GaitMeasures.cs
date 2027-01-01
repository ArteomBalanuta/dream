using Dream.Rendering.Contracts;
using OpenTK.Mathematics;

namespace Dream.Tests.Acceptance.Motion.GaitForm;

/// <summary>
/// What the form of a gait is measured as, on drawn frames of a figure on flat ground that faces +Z, so that +X is its
/// left. Lengths are world units. A measure that finds nothing to measure gives NaN, which passes no limit.
/// </summary>
internal static class GaitMeasures
{
    // A triangle wave reaches 1 or, with a key between two frames, never under a half; a curve of 8 even keys stays near .4.
    public const float CornerLimit = .45f;

    // Half the step between the eight directions of R065: more would be the neighbouring direction.
    public const float DirectionLimit = 22.5f;

    // The widest a lying body holds the pelvis over the ground: the outside of a hip, where the thigh's collider of
    // radius .14 stands .125 beside the pelvis, and 2 px.
    public const float LyingHeight = ((.125f + .14f) * Figure.Scale) + Figure.Visible;

    public static readonly Vector3 Forward = Vector3.UnitZ;
    public static readonly Vector3 Left = Vector3.UnitX;

    private static string Foot(bool left) => left ? HumanJoints.FootL : HumanJoints.FootR;

    private static Vector3 Root(Figure figure) => figure.Model.Row3.Xyz;

    private static float Rest(string joint, string other) =>
        (HumanJoints.RestPositions[Figure.Index(joint)] - HumanJoints.RestPositions[Figure.Index(other)]).Length;

    private static float Peak(IEnumerable<float> values)
    {
        float[] all = [.. values];
        return all.Length == 0 ? float.NaN : all.Max() - all.Min();
    }

    private static float Median(IEnumerable<float> values)
    {
        float[] all = [.. values.Order()];
        return all.Length == 0 ? float.NaN : all[all.Length / 2];
    }

    private static bool Down(Figure figure, bool left) => Feet.Lowest(figure, left) <= Figure.Pixel;

    /// <summary>
    /// How much higher the knee comes against its hip while its foot is in the air than it mostly is while the foot is
    /// down.
    /// </summary>
    public static float KneeLift(IReadOnlyList<Figure> frames, bool left)
    {
        float Height(Figure f) => f.At(left ? HumanJoints.ShinL : HumanJoints.ShinR).Y - f.At(left ? HumanJoints.ThighL : HumanJoints.ThighR).Y;
        float[] swinging = [.. frames.Where(f => !Down(f, left)).Select(Height)];
        float standing = Median(frames.Where(f => Down(f, left)).Select(Height));
        return swinging.Length == 0 ? float.NaN : swinging.Max() - standing;
    }

    /// <summary>The least height of the tip of the toe above the heel in a frame in which the foot lands.</summary>
    public static float HeelFirst(IReadOnlyList<Figure> frames, bool left)
    {
        List<float> found = [];
        for (int i = 1; i < frames.Count; i++)
        {
            if (Down(frames[i - 1], left) || !Down(frames[i], left)) continue;
            Vector3[] sole = Feet.Sole(frames[i], left);
            found.Add(sole[3].Y - sole[0].Y);
        }

        return found.Count == 0 ? float.NaN : found.Min();
    }

    /// <summary>The least height of the heel above the tip of the toe in the last frame before the foot is lifted.</summary>
    public static float ToeLast(IReadOnlyList<Figure> frames, bool left)
    {
        List<float> found = [];
        for (int i = 1; i < frames.Count; i++)
        {
            if (!Down(frames[i - 1], left) || Down(frames[i], left)) continue;
            Vector3[] sole = Feet.Sole(frames[i - 1], left);
            found.Add(sole[0].Y - sole[3].Y);
        }

        return found.Count == 0 ? float.NaN : found.Min();
    }

    /// <summary>The way the pelvis goes from one side of the body to the other.</summary>
    public static float PelvisSide(IReadOnlyList<Figure> cycle) => Peak(cycle.Select(f => Vector3.Dot(f.At(HumanJoints.Pelvis) - Root(f), Left)));

    public static float PelvisHeight(IReadOnlyList<Figure> cycle) => Peak(cycle.Select(f => f.At(HumanJoints.Pelvis).Y));

    /// <summary>The way a hip joint goes up and down against the other one: half their difference.</summary>
    public static float PelvisRoll(IReadOnlyList<Figure> cycle) => Peak(cycle.Select(f => (f.At(HumanJoints.ThighL).Y - f.At(HumanJoints.ThighR).Y) / 2f));

    /// <summary>
    /// The way a shoulder turns forward and back against the pelvis, against the legs: positive when the left shoulder is
    /// forward while the right foot leads. The turn of the hip line is taken at the width of the shoulders. Compared are
    /// the quarter of the frames in which each foot leads most.
    /// </summary>
    public static float CounterTurn(IReadOnlyList<Figure> cycle)
    {
        float widths = Rest(HumanJoints.UpperarmL, HumanJoints.UpperarmR) / Rest(HumanJoints.ThighL, HumanJoints.ThighR);
        float Ahead(Figure f, string left, string right) => Vector3.Dot(f.At(left) - f.At(right), Forward);
        float Twist(Figure f) => Ahead(f, HumanJoints.UpperarmL, HumanJoints.UpperarmR) - (widths * Ahead(f, HumanJoints.ThighL, HumanJoints.ThighR));

        Figure[] byLead = [.. cycle.OrderBy(f => Ahead(f, HumanJoints.FootL, HumanJoints.FootR))];
        int quarter = byLead.Length / 4;
        if (quarter == 0) return float.NaN;
        // Half, as each shoulder goes half of the difference of the two.
        return (byLead.Take(quarter).Average(Twist) - byLead.TakeLast(quarter).Average(Twist)) / 2f;
    }

    /// <summary>
    /// The sharpest corner of a joint's turning speed, as a share of the whole range of that speed. A corner is the change
    /// of speed within two frames. A curve of up to 5 keys cannot stay under a half: its speed has to go from one end of
    /// its range to the other and back in at most 4 corners.
    /// </summary>
    public static float SharpestCorner(IReadOnlyList<Figure> frames, string joint)
    {
        int index = Figure.Index(joint);
        Vector3[] speeds = [.. Enumerable.Range(1, Math.Max(frames.Count - 1, 0)).Select(i => Step(frames[i - 1], frames[i], index))];
        float range = 0f, corner = 0f;
        for (int i = 0; i < speeds.Length; i++)
        {
            for (int j = i + 1; j < speeds.Length; j++) range = MathF.Max(range, (speeds[j] - speeds[i]).LengthSquared);
            if (i >= 2) corner = MathF.Max(corner, (speeds[i] - speeds[i - 2]).LengthSquared);
        }

        return range > 0f ? MathF.Sqrt(corner / range) : float.NaN;
    }

    /// <summary>The largest turn in degrees of the joint against its first frame.</summary>
    public static float Swing(IReadOnlyList<Figure> frames, string joint)
    {
        int index = Figure.Index(joint);
        return frames.Count == 0 ? float.NaN : frames.Max(f => Figure.Degrees(frames[0], f, index));
    }

    // The turn from one frame to the next as axis times angle in radians.
    private static Vector3 Step(Figure before, Figure after, int joint)
    {
        Quaternion step = before.Turn(joint).Inverted() * after.Turn(joint);
        if (step.W < 0f) step = new Quaternion(-step.Xyz, -step.W);
        float sine = step.Xyz.Length;
        return sine > 1e-9f ? step.Xyz * (2f * MathF.Atan2(sine, step.W) / sine) : Vector3.Zero;
    }

    /// <summary>
    /// The way a foot goes against the body while it is down, over all such frames. A foot that carries a travelling body
    /// goes against the travel.
    /// </summary>
    public static Vector3 Stride(IReadOnlyList<Figure> frames, bool left)
    {
        Vector3 way = Vector3.Zero;
        for (int i = 1; i < frames.Count; i++)
        {
            if (!Down(frames[i - 1], left) || !Down(frames[i], left)) continue;
            way += (frames[i].At(Foot(left)) - Root(frames[i])) - (frames[i - 1].At(Foot(left)) - Root(frames[i - 1]));
        }

        return way with { Y = 0f };
    }

    /// <summary>
    /// The angle in degrees between the way the planted foot shows and the travel. NaN when the foot goes less than a
    /// visible way while it is down.
    /// </summary>
    public static float StrideOffTravel(IReadOnlyList<Figure> frames, bool left, Vector3 travel)
    {
        Vector3 way = -Stride(frames, left);
        if (way.Length < Figure.Visible) return float.NaN;
        return MathHelper.RadiansToDegrees(MathF.Acos(Math.Clamp(Vector3.Dot(way.Normalized(), travel.Normalized()), -1f, 1f)));
    }

    /// <summary>The mean turn in degrees of the line of the shoulders against the facing, over the frames.</summary>
    public static float ChestTurn(IReadOnlyList<Figure> frames)
    {
        if (frames.Count == 0) return float.NaN;
        float Turn(Figure f)
        {
            Vector3 line = f.At(HumanJoints.UpperarmL) - f.At(HumanJoints.UpperarmR);
            return MathHelper.RadiansToDegrees(MathF.Atan2(-Vector3.Dot(line, Forward), Vector3.Dot(line, Left)));
        }

        return frames.Average(Turn);
    }

    /// <summary>How far the neck stands from the vertical over the pelvis, toward <paramref name="direction"/>.</summary>
    public static float Lean(Figure figure, Vector3 direction) => Vector3.Dot(figure.At(HumanJoints.Neck) - figure.At(HumanJoints.Pelvis), direction);

    /// <summary>What a fall does, from the frames that follow the death.</summary>
    public readonly record struct Fall(float FirstThird, float SecondThird, float LastThird, float EndHeight, float Stirred);

    /// <summary>
    /// The pelvis falls from the first frame in which it is a pixel lower than at the start until it is within a pixel of
    /// its lowest; the speeds are the mean ones of the thirds of that time, in units per frame. Stirred is how far it is
    /// from its last place at most, from half a second after that on.
    /// </summary>
    public static Fall Death(IReadOnlyList<Figure> frames, float seconds)
    {
        Fall none = new(float.NaN, float.NaN, float.NaN, float.NaN, float.NaN);
        if (frames.Count == 0) return none;
        Vector3[] pelvis = [.. frames.Select(f => f.At(HumanJoints.Pelvis))];
        float lowest = pelvis.Min(p => p.Y);
        int start = Array.FindIndex(pelvis, p => p.Y < pelvis[0].Y - Figure.Pixel);
        int contact = Array.FindIndex(pelvis, p => p.Y <= lowest + Figure.Pixel);
        int resting = contact + (int)MathF.Round(.5f / seconds);
        if (start < 0 || contact - start < 3 || resting >= pelvis.Length) return none;

        float Speed(int third)
        {
            int from = start + ((contact - start) * third / 3), to = start + ((contact - start) * (third + 1) / 3);
            return (pelvis[from].Y - pelvis[to].Y) / (to - from);
        }

        float stirred = pelvis.Skip(resting).Max(p => (p - pelvis[^1]).Length);
        return new Fall(Speed(0), Speed(1), Speed(2), pelvis[^1].Y, stirred);
    }

    /// <summary>What is wrong with a fall; nothing for a fall with weight.</summary>
    public static List<string> Faults(Fall fall)
    {
        List<string> faults = [];
        if (!(fall.SecondThird > fall.FirstThird && fall.LastThird > fall.SecondThird))
        {
            faults.Add($"the pelvis does not fall ever faster until contact: {fall.FirstThird:0.0000}, {fall.SecondThird:0.0000}, "
                + $"{fall.LastThird:0.0000} units a frame in the thirds of the fall (NaN: no fall with half a second of rest)");
        }

        if (!(fall.EndHeight <= LyingHeight)) faults.Add($"the pelvis ends {fall.EndHeight:0.000} over the ground, limit {LyingHeight:0.000}");
        if (!(fall.Stirred < Figure.Pixel)) faults.Add($"the pelvis moves {fall.Stirred:0.000} after it has come to rest, limit {Figure.Pixel:0.000}");
        return faults;
    }
}
