using OpenTK.Mathematics;

namespace Dream.Rendering.Animation;

// Turns and weights the stages share. Angles are radians unless a name says degrees.
internal static class Rotations
{
    public static Quaternion AboutX(float angle) => new(MathF.Sin(angle / 2f), 0f, 0f, MathF.Cos(angle / 2f));

    public static Quaternion AboutY(float angle) => new(0f, MathF.Sin(angle / 2f), 0f, MathF.Cos(angle / 2f));

    public static Quaternion AboutZ(float angle) => new(0f, 0f, MathF.Sin(angle / 2f), MathF.Cos(angle / 2f));

    public static Quaternion Inverse(Quaternion turn) => new(-turn.X, -turn.Y, -turn.Z, turn.W);

    public static Vector3 Rotate(Quaternion turn, Vector3 vector)
    {
        Vector3 twice = 2f * Vector3.Cross(turn.Xyz, vector);
        return vector + (turn.W * twice) + Vector3.Cross(turn.Xyz, twice);
    }

    // The angle as the nearest one to zero.
    public static float Wrap(float angle) => MathF.IEEERemainder(angle, MathF.Tau);

    public static float Radians(float degrees) => degrees * (MathF.PI / 180f);

    public static float Degrees(float radians) => radians * (180f / MathF.PI);

    public static float Smoothstep(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return t * t * (3f - (2f * t));
    }

    // The share of the way a value that follows with this lag goes in a frame.
    public static float Follow(float seconds, float lag) => 1f - MathF.Exp(-seconds / lag);

    // The shorter way round.
    public static Quaternion Between(Quaternion from, Quaternion to, float weight)
    {
        if (weight <= 0f)
        {
            return from;
        }

        if (weight >= 1f)
        {
            return to;
        }

        if (Vector3.Dot(from.Xyz, to.Xyz) + (from.W * to.W) < 0f)
        {
            to = new Quaternion(-to.X, -to.Y, -to.Z, -to.W);
        }

        return Quaternion.Slerp(from, to, weight);
    }

    // The smallest turn that takes one unit direction to another.
    public static Quaternion FromTo(Vector3 from, Vector3 to)
    {
        float dot = Vector3.Dot(from, to);
        if (dot < -.9999f)
        {
            Vector3 across = MathF.Abs(from.X) < .9f ? Vector3.UnitX : Vector3.UnitY;
            return new Quaternion(Vector3.Cross(from, across).Normalized(), 0f);
        }

        return new Quaternion(Vector3.Cross(from, to), 1f + dot).Normalized();
    }

    // The turn that brings X, Y and Z to these three unit vectors, which stand at right angles.
    public static Quaternion FromAxes(Vector3 x, Vector3 y, Vector3 z)
    {
        float trace = x.X + y.Y + z.Z;
        Quaternion turn =
            trace > 0f ? new Quaternion(y.Z - z.Y, z.X - x.Z, x.Y - y.X, 1f + trace)
            : x.X > y.Y && x.X > z.Z ? new Quaternion(1f + x.X - y.Y - z.Z, y.X + x.Y, z.X + x.Z, y.Z - z.Y)
            : y.Y > z.Z ? new Quaternion(y.X + x.Y, 1f + y.Y - x.X - z.Z, z.Y + y.Z, z.X - x.Z)
            : new Quaternion(z.X + x.Z, z.Y + y.Z, 1f + z.Z - x.X - y.Y, x.Y - y.X);
        return turn.Normalized();
    }

    // A turn as axis times angle, the shorter way round, and back.
    public static Vector3 ToVector(Quaternion turn)
    {
        float sign = turn.W < 0f ? -1f : 1f;
        Vector3 axis = turn.Xyz * sign;
        float length = axis.Length;
        return length > 1e-7f ? axis * (2f * MathF.Atan2(length, turn.W * sign) / length) : axis * 2f;
    }

    public static Quaternion FromVector(Vector3 vector)
    {
        float angle = vector.Length;
        float scale = angle > 1e-6f ? MathF.Sin(angle / 2f) / angle : .5f;
        return new Quaternion(vector * scale, MathF.Cos(angle / 2f));
    }

    // Degrees of a turn as a swing about X (flex) and Z (side) after a twist about Y, as clip_format.json measures.
    public static (float Flex, float Side, float Twist) SwingTwist(Quaternion turn)
    {
        float scale = (turn.W < 0f ? -1f : 1f) / turn.Length;
        float x = turn.X * scale, y = turn.Y * scale, z = turn.Z * scale, w = turn.W * scale;
        float length = MathF.Sqrt((y * y) + (w * w));
        (float ty, float tw) = length > 1e-9f ? (y / length, w / length) : (0f, 1f);
        float sx = (x * tw) + (z * ty), sz = (z * tw) - (x * ty), sw = (w * tw) + (y * ty);
        float across = MathF.Sqrt((sx * sx) + (sz * sz));
        float per = across > 1e-12f ? Degrees(2f * MathF.Atan2(across, sw)) / across : 0f;
        return (sx * per, sz * per, Degrees(2f * MathF.Atan2(ty, tw)));
    }

    public static Quaternion FromSwingTwist(float flex, float side, float twist) =>
        FromVector(new Vector3(Radians(flex), 0f, Radians(side))) * AboutY(Radians(twist));
}
