using Dream.Rendering.Contracts;
using OpenTK.Mathematics;

namespace Dream.Tests.Acceptance.Motion.Casts;

/// <summary>
/// What is measured on a drawn figure that casts. The figure stands on y = 0 at x = z = 0 and faces +Z, its left is +X.
/// Angles about the vertical follow the effect convention: 0 is straight ahead, negative is the figure's left.
/// </summary>
internal static class CastMeasures
{
    /// <summary>Model units in one metre of the art and of the blade trail.</summary>
    public const float UnitsPerMetre = 1.408f;

    /// <summary>World units in one metre of the blade trail, on the figure as drawn.</summary>
    public const float WorldPerMetre = UnitsPerMetre * Figure.Scale;

    // "Within 15 degrees of SkillDirection" (R278).
    public const float AimDegrees = 15f;

    // "At least 10 px at a hand" (R280).
    public const float OtherPose = 10f * Figure.Pixel;

    // The blade against the trail: the tolerances of today's clip test (PlayerCleaveClipTests).
    public const float PathDegrees = 10f;
    public const float PathRadiusMetres = .15f;
    public const float PathHeightMetres = .12f;

    // The path of commit 1fbfac0d: 120 degrees from the left end to the right end at 1 m, falling from 1.4 m to 1 m,
    // measured with a blade that ends .8 m from the fist.
    public const float SweepDegrees = 120f;
    public const float TipRadiusMetres = 1f;
    public const float BladeMetres = .8f;

    public static float PathAngle(float progress) => (SweepDegrees * progress) - (SweepDegrees / 2f);

    public static float PathHeight(float progress) => 1.4f - (.4f * progress);

    public static string Grip(bool left) => left ? HumanJoints.GripL : HumanJoints.GripR;

    public static Vector3 Hand(Figure figure, bool left) => figure.Socket(Grip(left)).Row3.Xyz;

    public static Vector3 Shoulder(Figure figure, bool left) =>
        figure.At(left ? HumanJoints.UpperarmL : HumanJoints.UpperarmR);

    /// <summary>A point of the held item: <paramref name="at"/> is in the item's frame, +Y along the item.</summary>
    public static Vector3 ItemPoint(Figure figure, bool left, Vector3 at) =>
        Vector3.TransformPosition(at, figure.Socket(Grip(left)));

    /// <summary>The direction that many degrees from the facing, positive to the figure's left.</summary>
    public static Vector3 Aim(float degrees)
    {
        (float sin, float cos) = MathF.SinCos(MathHelper.DegreesToRadians(degrees));
        return new Vector3(sin, 0f, cos);
    }

    public static float DegreesBetween(Vector3 a, Vector3 b) =>
        MathHelper.RadiansToDegrees(MathF.Atan2(Vector3.Cross(a, b).Length, Vector3.Dot(a, b)));

    /// <summary>
    /// The smallest angle to the aim, seen from the shoulder, of a hand that left its place (by 2 px against the same
    /// figure without the cast), or of the head of a staff that did; infinite when nothing moved.
    /// </summary>
    public static float AimError(Figure cast, Figure without, Vector3 aim, Vector3? staffHead = null, bool staffInLeft = false)
    {
        float best = float.PositiveInfinity;
        foreach (bool left in new[] { true, false })
        {
            if (Vector3.Distance(Hand(cast, left), Hand(without, left)) >= Figure.Visible)
            {
                best = MathF.Min(best, DegreesBetween(Hand(cast, left) - Shoulder(cast, left), aim));
            }
        }

        if (staffHead is { } head
            && Vector3.Distance(ItemPoint(cast, staffInLeft, head), ItemPoint(without, staffInLeft, head)) >= Figure.Visible)
        {
            best = MathF.Min(best, DegreesBetween(ItemPoint(cast, staffInLeft, head) - Shoulder(cast, staffInLeft), aim));
        }

        return best;
    }

    /// <summary>How far the farther of the two hands is from where it is in the other figure.</summary>
    public static float HandsApart(Figure a, Figure b) =>
        MathF.Max(Vector3.Distance(Hand(a, true), Hand(b, true)), Vector3.Distance(Hand(a, false), Hand(b, false)));

    /// <summary>How far the other hand is from the second grip of the item in the main hand.</summary>
    public static float OffGrip(Figure figure, Vector3 secondHand) => Vector3.Distance(
        ItemPoint(figure, figure.MainHandInLeft, secondHand), Hand(figure, !figure.MainHandInLeft));

    /// <summary>How far pelvis, knees or feet are from where they are in the other figure.</summary>
    public static float LowerBodyApart(Figure a, Figure b) => new[]
    {
        HumanJoints.Pelvis, HumanJoints.ShinL, HumanJoints.ShinR, HumanJoints.FootL, HumanJoints.FootR,
    }.Max(joint => Vector3.Distance(a.At(joint), b.At(joint)));

    /// <summary>
    /// Why the tip of the reference blade in the main hand is off the trail path at this share of the hit window, or
    /// null when it is on it.
    /// </summary>
    public static string? OffPath(Figure figure, float progress)
    {
        Vector3 tip = ItemPoint(figure, figure.MainHandInLeft, Vector3.UnitY * (BladeMetres * UnitsPerMetre)) / WorldPerMetre;
        float angle = -MathHelper.RadiansToDegrees(MathF.Atan2(tip.X, tip.Z));
        float radius = tip.Xz.Length;
        bool on = MathF.Abs(angle - PathAngle(progress)) <= PathDegrees
            && MathF.Abs(radius - TipRadiusMetres) <= PathRadiusMetres
            && MathF.Abs(tip.Y - PathHeight(progress)) <= PathHeightMetres;
        return on ? null
            : $"at {progress:F2} of the window the blade tip is at {angle:F1} degrees, {radius:F2} m out and {tip.Y:F2} m high; "
                + $"the trail is at {PathAngle(progress):F1} (+-{PathDegrees}), {TipRadiusMetres:F2} m (+-{PathRadiusMetres}) "
                + $"and {PathHeight(progress):F2} m (+-{PathHeightMetres})";
    }
}
