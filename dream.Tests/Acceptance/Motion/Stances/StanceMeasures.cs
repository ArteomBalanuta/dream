using Dream.Rendering.Contracts;
using OpenTK.Mathematics;

namespace Dream.Tests.Acceptance.Motion.Stances;

/// <summary>
/// How a figure that faces +Z holds what is in its hands, and how an action moves it. An item's grip is its origin and
/// its length runs along its +Y (D-2), so the shaft of a held weapon is the Y axis of the grip socket.
/// </summary>
internal static class StanceMeasures
{
    public static Vector3 Grip(Figure figure, bool left) => figure.Socket(Name(left)).Row3.Xyz;

    public static Vector3 Shaft(Figure figure, bool left) => figure.Socket(Name(left)).Row1.Xyz.Normalized();

    /// <summary>How much higher, on average, the hand is with the item than without it.</summary>
    public static float Raised(IReadOnlyList<Figure> with, IReadOnlyList<Figure> without, bool left) =>
        with.Average(f => Grip(f, left).Y) - without.Average(f => Grip(f, left).Y);

    /// <summary>The distance of the other hand's grip from the line of the shaft held in the main hand.</summary>
    public static float OffShaft(Figure figure, bool mainLeft) =>
        Vector3.Cross(Grip(figure, !mainLeft) - Grip(figure, mainLeft), Shaft(figure, mainLeft)).Length;

    /// <summary>How far the two hands are apart along the shaft.</summary>
    public static float AlongShaft(Figure figure, bool mainLeft) =>
        MathF.Abs(Vector3.Dot(Grip(figure, !mainLeft) - Grip(figure, mainLeft), Shaft(figure, mainLeft)));

    /// <summary>How far the hand is to the figure's left of its pelvis, in model units; negative is to the right.</summary>
    public static float Lateral(Figure figure, bool left) => (Grip(figure, left).X - figure.At(HumanJoints.Pelvis).X) / Figure.Scale;

    /// <summary>The least distance of the shaft, a model unit to each side of the grip, from the chest's capsule, in model units.</summary>
    public static float ShaftFromChest(Figure figure, bool mainLeft)
    {
        HumanCollider chest = HumanJoints.Colliders[0];
        string joint = HumanJoints.Names[chest.Joint];
        Vector3 a = figure.Carried(joint, chest.A), b = figure.Carried(joint, chest.B);
        Vector3 grip = Grip(figure, mainLeft), shaft = Shaft(figure, mainLeft) * Figure.Scale;
        float least = float.PositiveInfinity;
        for (int i = -20; i <= 20; i++) least = MathF.Min(least, Distance(grip + (shaft * (i / 20f)), a, b));
        return least / Figure.Scale;
    }

    /// <summary>
    /// The distance, in model units, of the right shoulder's joint from the shaft (two units to each side of the grip),
    /// and whether the shaft passes above the joint there.
    /// </summary>
    public static (float Distance, bool Above) ShaftFromShoulder(Figure figure)
    {
        Vector3 shoulder = figure.At(HumanJoints.UpperarmR);
        Vector3 grip = Grip(figure, false), shaft = Shaft(figure, false) * Figure.Scale;
        Vector3 closest = Closest(shoulder, grip - (2f * shaft), grip + (2f * shaft));
        return ((closest - shoulder).Length / Figure.Scale, closest.Y > shoulder.Y);
    }

    /// <summary>The most that either hand, or a point a model unit up a shaft, lies elsewhere in the second figure.</summary>
    public static float Apart(Figure first, Figure second) => new[] { false, true }.Max(left => MathF.Max(
        (Grip(first, left) - Grip(second, left)).Length,
        (Grip(first, left) + (Shaft(first, left) * Figure.Scale) - Grip(second, left) - (Shaft(second, left) * Figure.Scale)).Length));

    /// <summary>The turns the line of the shoulders makes about the vertical, from the first frame to the last.</summary>
    public static float Turns(IReadOnlyList<Figure> frames)
    {
        float sum = 0f;
        for (int i = 1; i < frames.Count; i++)
        {
            float step = Yaw(frames[i]) - Yaw(frames[i - 1]);
            sum += MathF.IEEERemainder(step, MathF.Tau);
        }

        return MathF.Abs(sum) / MathF.Tau;
    }

    /// <summary>The frame in which the joint is turned furthest from the control's, and by how many degrees.</summary>
    public static (int Frame, float Degrees) Peak(IReadOnlyList<Figure> control, IReadOnlyList<Figure> cast, string joint)
    {
        int index = Figure.Index(joint);
        return Enumerable.Range(0, cast.Count).Select(i => (i, Figure.Degrees(control[i], cast[i], index))).MaxBy(p => p.Item2);
    }

    /// <summary>Where the pelvis is drawn in each frame, seen from where the control draws it.</summary>
    public static Vector3[] RootOffsets(IReadOnlyList<Figure> control, IReadOnlyList<Figure> cast) =>
        [.. cast.Select((f, i) => f.At(HumanJoints.Pelvis) - control[i].At(HumanJoints.Pelvis))];

    private static float Yaw(Figure figure)
    {
        Vector3 across = figure.At(HumanJoints.UpperarmL) - figure.At(HumanJoints.UpperarmR);
        return MathF.Atan2(across.Z, across.X);
    }

    private static Vector3 Closest(Vector3 point, Vector3 a, Vector3 b) =>
        a + ((b - a) * Math.Clamp(Vector3.Dot(point - a, b - a) / (b - a).LengthSquared, 0f, 1f));

    private static float Distance(Vector3 point, Vector3 a, Vector3 b) => (Closest(point, a, b) - point).Length;

    private static string Name(bool left) => left ? HumanJoints.GripL : HumanJoints.GripR;
}
