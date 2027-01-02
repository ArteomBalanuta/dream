using Dream.Rendering.Contracts;
using OpenTK.Mathematics;

namespace Dream.Rendering.Animation;

// The turns of a leg's joints, each against the joint it hangs on.
internal record struct LegTurns(Quaternion Thigh, Quaternion Shin, Quaternion Foot, Quaternion Toe);

// The bones of one leg at rest, and the two angles that bring its ankle to a place. The knee is a hinge about its own
// X, as the clips have it, so a leg sent to where its clip has the foot comes out as in the clip.
internal sealed class Leg
{
    private static readonly int Pelvis = HumanJoints.IndexOf(HumanJoints.Pelvis);

    private readonly int _thigh, _shin, _foot, _toe;
    private readonly Vector3 _upper, _lower, _pin;
    private readonly float _fixed, _swing, _offset;

    private Leg(string thigh, string shin, string foot, string toe, float side)
    {
        (_thigh, _shin, _foot, _toe) = (HumanJoints.IndexOf(thigh), HumanJoints.IndexOf(shin), HumanJoints.IndexOf(foot), HumanJoints.IndexOf(toe));
        Hip = HumanJoints.RestPositions[_thigh] - HumanJoints.RestPositions[Pelvis];
        _upper = HumanJoints.RestPositions[_shin] - HumanJoints.RestPositions[_thigh];
        _lower = HumanJoints.RestPositions[_foot] - HumanJoints.RestPositions[_shin];
        string skirt = side > 0f ? HumanJoints.SkirtSide1L : HumanJoints.SkirtSide1R;
        _pin = HumanJoints.RestPositions[HumanJoints.IndexOf(skirt)] - HumanJoints.RestPositions[_thigh];
        Ball = HumanJoints.RestPositions[_toe] - HumanJoints.RestPositions[_foot];
        Vector3 ankle = HumanJoints.RestPositions[_foot], toes = HumanJoints.RestPositions[_toe];

        // The sole at rest, as the clips' tools measure it: the back of the heel, both sides of the ball, the tip.
        Heel = new Vector3(side * .155f, 0f, -.08f) - ankle;
        InnerBall = new Vector3(side * .12f, 0f, .13f) - toes;
        OuterBall = new Vector3(side * .215f, 0f, .13f) - toes;
        Tip = new Vector3(side * .17f, 0f, .18f) - toes;

        // The square of the distance from hip to ankle is fixed + 2 swing cos(knee - offset).
        float cos = (_upper.Y * _lower.Y) + (_upper.Z * _lower.Z), sin = (_upper.Z * _lower.Y) - (_upper.Y * _lower.Z);
        _fixed = _upper.LengthSquared + _lower.LengthSquared + (2f * _upper.X * _lower.X);
        _swing = MathF.Sqrt((cos * cos) + (sin * sin));
        _offset = MathF.Atan2(sin, cos);
        // The knee does not bend forward, so the leg is longest when it is straight.
        Reach = (_upper + _lower).Length;
    }

    public static Leg[] Both { get; } =
    [
        new(HumanJoints.ThighL, HumanJoints.ShinL, HumanJoints.FootL, HumanJoints.ToeL, 1f),
        new(HumanJoints.ThighR, HumanJoints.ShinR, HumanJoints.FootR, HumanJoints.ToeR, -1f),
    ];

    // From the pelvis to the hip, and from the ankle to the joint of the toes.
    public Vector3 Hip { get; }

    public Vector3 Ball { get; }

    // Points of the sole: the heel from the ankle, the others from the joint of the toes.
    public Vector3 Heel { get; }

    public Vector3 InnerBall { get; }

    public Vector3 OuterBall { get; }

    public Vector3 Tip { get; }

    public float Reach { get; }

    // Ankle, turn and toes of a pose in rig space, and the axis its knee bends on.
    public void Read(
        Quaternion[] turns, Vector3 pelvis, out Vector3 hip, out Vector3 ankle, out Quaternion foot, out float toe, out Vector3 knee)
    {
        Quaternion above = turns[Pelvis];
        hip = HumanJoints.RestPositions[Pelvis] + pelvis + Rotations.Rotate(above, Hip);
        Quaternion thigh = above * turns[_thigh];
        Quaternion shin = thigh * turns[_shin];
        ankle = hip + Rotations.Rotate(thigh, _upper) + Rotations.Rotate(shin, _lower);
        foot = shin * turns[_foot];
        toe = 2f * MathF.Atan(turns[_toe].X / turns[_toe].W);
        knee = Rotations.Rotate(thigh, Vector3.UnitX);
    }

    public Vector3 HipOf(Quaternion[] turns, Vector3 pelvis) =>
        HumanJoints.RestPositions[Pelvis] + pelvis + Rotations.Rotate(turns[Pelvis], Hip);

    // How far the middle of the thigh is from where a skirt hangs on the hips beside it.
    public float FromSkirt(Quaternion[] turns)
    {
        Vector3 thigh = Rotations.Rotate(turns[_thigh], _upper);
        float part = Math.Clamp(Vector3.Dot(_pin, thigh) / thigh.LengthSquared, 0f, 1f);
        return (_pin - (thigh * part)).Length;
    }

    // The way to the middle of the body, in rig space, for each unit that the thigh has to get away from the skirt.
    public Vector3 Inward(Quaternion[] turns)
    {
        Vector3 inward = Rotations.Rotate(turns[Pelvis], new Vector3(-_pin.X, 0f, 0f));
        return new Vector3(inward.X, 0f, inward.Z).Normalized() * (Reach / _pin.Length);
    }

    // The lowest point of the sole over the ground.
    public float Lowest(Vector3 ankle, Quaternion foot, float toe)
    {
        float ball = ankle.Y + Rotations.Rotate(foot, Ball).Y;
        Quaternion toes = foot * Rotations.AboutX(toe);
        return MathF.Min(
            MathF.Min(ankle.Y + Rotations.Rotate(foot, Heel).Y, ball + Rotations.Rotate(toes, Tip).Y),
            ball + MathF.Min(Rotations.Rotate(toes, InnerBall).Y, Rotations.Rotate(toes, OuterBall).Y));
    }

    // Writes the leg that holds the foot there, as far as it reaches. Everything is in rig space.
    // The knee's bend is held between the two angles; the bend written is given back.
    public float Write(
        Quaternion[] turns, Vector3 pelvis, Vector3 ankle, Quaternion foot, float toe, Vector3 knee, float reach,
        float leastBend = 0f, float mostBend = MathF.PI)
    {
        Quaternion above = turns[Pelvis];
        Vector3 hip = HumanJoints.RestPositions[Pelvis] + pelvis + Rotations.Rotate(above, Hip);
        Vector3 way = ankle - hip;
        float length = way.Length;
        Vector3 down = length > 1e-4f ? way / length : -Vector3.UnitY;
        length = Math.Clamp(length, .15f, MathF.Min(reach, Reach));

        float bend = Math.Clamp(((length * length) - _fixed) / (2f * _swing), -1f, 1f);
        float angle = Math.Clamp(MathF.Max(_offset + MathF.Acos(bend), 0f), leastBend, mostBend);
        Quaternion shin = Rotations.AboutX(angle);
        Vector3 leg = (_upper + Rotations.Rotate(shin, _lower)).Normalized();
        Quaternion thigh = Frame(down, knee) * Rotations.Inverse(Frame(leg, Vector3.UnitX));
        turns[_thigh] = JointLimits.Clamp(_thigh, (Rotations.Inverse(above) * thigh).Normalized());
        thigh = above * turns[_thigh];
        turns[_shin] = shin;
        // A leg at the end of its reach would ask more of the ankle than it can give.
        turns[_foot] = JointLimits.Clamp(_foot, (Rotations.Inverse(thigh * shin) * foot).Normalized());
        turns[_toe] = Rotations.AboutX(toe);
        return angle;
    }

    public LegTurns Turns(Quaternion[] turns) => new(turns[_thigh], turns[_shin], turns[_foot], turns[_toe]);

    // Radians between two poses of the leg, in the order thigh, shin, foot, toes.
    public static Vector4 Between(in LegTurns from, in LegTurns to) =>
        new(Angle(from.Thigh, to.Thigh), Angle(from.Shin, to.Shin), Angle(from.Foot, to.Foot), Angle(from.Toe, to.Toe));

    // Holds each joint to so far from where it was shown. Whether one of them had to be held.
    public bool Hold(Quaternion[] turns, in LegTurns shown, Vector4 most) =>
        Held(turns, _thigh, shown.Thigh, most.X)
        | Held(turns, _shin, shown.Shin, most.Y)
        | Held(turns, _foot, shown.Foot, most.Z)
        | Held(turns, _toe, shown.Toe, most.W);

    private static bool Held(Quaternion[] turns, int joint, Quaternion shown, float most)
    {
        float asked = Angle(shown, turns[joint]);
        if (asked <= most)
        {
            return false;
        }

        turns[joint] = Rotations.Between(shown, turns[joint], most / asked);
        return true;
    }

    private static float Angle(Quaternion from, Quaternion to) => Rotations.ToVector(to * Rotations.Inverse(from)).Length;

    // The bend of the knee in a pose, radians.
    public float Bend(Quaternion[] turns) => 2f * MathF.Atan(turns[_shin].X / turns[_shin].W);

    // The turn that brings -Y to the leg's direction and X as near to the knee's axis as it can.
    private static Quaternion Frame(Vector3 down, Vector3 knee)
    {
        Vector3 x = knee - (Vector3.Dot(knee, down) * down);
        x = x.LengthSquared > 1e-8f ? x.Normalized() : Vector3.Cross(down, MathF.Abs(down.Z) < .9f ? Vector3.UnitZ : Vector3.UnitY).Normalized();
        Vector3 z = Vector3.Cross(x, -down);
        return Rotations.FromAxes(x, -down, z);
    }
}
