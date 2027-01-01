using System.Numerics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills.Support.Poses;

// One moment of a figure, in metres, with the ground at height 0. Left and right are the figure's own; +X is its left and
// +Z is where it looks at rest. A hinge is the axis its limb bends about in the right sense. A grip is where a held thing
// sits and Along the way a blade points from there.
internal sealed record Pose(
    Vector3 Pelvis, Vector3 Head,
    Limb LeftArm, Limb RightArm, Limb LeftLeg, Limb RightLeg,
    Vector3 LeftGrip, Vector3 LeftAlong, Vector3 RightGrip, Vector3 RightAlong);

// Upper joint, middle joint, end, and the hinge as the upper bone has turned it.
internal readonly record struct Limb(Vector3 Top, Vector3 Middle, Vector3 End, Vector3 Hinge);

// The measures of a pose, on plain data.
internal static class Figure
{
    // Own reading: a joint may lie this far the wrong way before it counts as bent backwards.
    private const float BackwardDegrees = 20f;

    // Own reading: a weapon or hand closer than this to the line from pelvis to head is inside the body, whose chest is
    // about twice as thick.
    private const float BodyMetres = 0.08f;

    // Requirement R074/R075 allows a little into the ground, as a blow into the earth does: own reading, lenient.
    private const float UnderGroundMetres = 0.15f;

    // What is wrong with a pose. weapon: metres from the grip to the tip, 0 for a bare hand; left: held in the left hand.
    public static IEnumerable<string> Faults(Pose pose, float weapon, bool left, bool bare = false)
    {
        foreach ((string name, Limb limb) in new[]
        {
            ("left elbow", pose.LeftArm), ("right elbow", pose.RightArm),
            ("left knee", pose.LeftLeg), ("right knee", pose.RightLeg)
        })
        {
            if (Backward(limb))
            {
                yield return $"the {name} bends the wrong way";
            }
        }

        foreach ((string name, Vector3 from, Vector3 to) in Held(pose, weapon, left, bare))
        {
            float near = SegmentDistance(from, to, pose.Pelvis, pose.Head);
            if (near < BodyMetres)
            {
                yield return $"the {name} goes through the body ({near:0.00} m from the line pelvis to head)";
            }

            float low = MathF.Min(from.Y, to.Y);
            if (low < -UnderGroundMetres)
            {
                yield return $"the {name} is {-low:0.00} m under the ground";
            }
        }
    }

    public static bool Backward(Limb limb)
    {
        Vector3 upper = Vector3.Normalize(limb.Middle - limb.Top);
        Vector3 lower = Vector3.Normalize(limb.End - limb.Middle);
        return Vector3.Dot(Vector3.Cross(upper, lower), limb.Hinge) < -MathF.Sin(BackwardDegrees * MathF.PI / 180f);
    }

    private static IEnumerable<(string, Vector3, Vector3)> Held(Pose pose, float weapon, bool left, bool bare)
    {
        if (bare)
        {
            yield return ("left hand", pose.LeftArm.End, pose.LeftArm.End);
            yield return ("right hand", pose.RightArm.End, pose.RightArm.End);
            yield break;
        }

        Vector3 grip = left ? pose.LeftGrip : pose.RightGrip;
        yield return ("weapon", grip, grip + (Vector3.Normalize(left ? pose.LeftAlong : pose.RightAlong) * weapon));
    }

    // The shortest way between two segments, either of which may be a point.
    public static float SegmentDistance(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        static float ToSegment(Vector3 p, Vector3 from, Vector3 to)
        {
            Vector3 along = to - from;
            float length = along.LengthSquared();
            float t = length < 1e-9f ? 0f : Math.Clamp(Vector3.Dot(p - from, along) / length, 0f, 1f);
            return Vector3.Distance(p, from + (along * t));
        }

        float best = MathF.Min(MathF.Min(ToSegment(a, c, d), ToSegment(b, c, d)), MathF.Min(ToSegment(c, a, b), ToSegment(d, a, b)));

        // Two segments that pass each other are closest somewhere in between both.
        Vector3 u = b - a, v = d - c, w = a - c;
        float uu = u.LengthSquared(), uv = Vector3.Dot(u, v), vv = v.LengthSquared(), uw = Vector3.Dot(u, w), vw = Vector3.Dot(v, w);
        float det = (uu * vv) - (uv * uv);
        if (det > 1e-9f)
        {
            float s = ((uv * vw) - (vv * uw)) / det;
            float t = ((uu * vw) - (uv * uw)) / det;
            if (s is > 0f and < 1f && t is > 0f and < 1f)
            {
                best = MathF.Min(best, Vector3.Distance(a + (u * s), c + (v * t)));
            }
        }

        return best;
    }

    // A bow is drawn when the hands come together and later, in the same clip, stand far apart. Own reading, lenient:
    // nocked within 0.3 m, drawn at 0.45 m or more (a full draw of this figure is about 0.6 m).
    public static bool Draws(IReadOnlyList<Pose> clip)
    {
        bool nocked = false;
        foreach (Pose pose in clip)
        {
            float apart = Vector3.Distance(pose.LeftArm.End, pose.RightArm.End);
            nocked |= apart <= 0.3f;
            if (nocked && apart >= 0.45f)
            {
                return true;
            }
        }

        return false;
    }

    // Another pose: somewhere an elbow or hand is elsewhere by 0.1 m (own reading), at the same part of the clip.
    public static bool Differs(IReadOnlyList<Pose> one, IReadOnlyList<Pose> other)
    {
        for (int i = 0; i < 32; i++)
        {
            Pose a = one[i * (one.Count - 1) / 31];
            Pose b = other[i * (other.Count - 1) / 31];
            if (Vector3.Distance(a.LeftArm.End, b.LeftArm.End) > 0.1f || Vector3.Distance(a.RightArm.End, b.RightArm.End) > 0.1f
                || Vector3.Distance(a.LeftArm.Middle, b.LeftArm.Middle) > 0.1f || Vector3.Distance(a.RightArm.Middle, b.RightArm.Middle) > 0.1f)
            {
                return true;
            }
        }

        return false;
    }

    // Made-up poses. Standing with a blade held forward, which every measure lets pass.
    public static Pose Standing { get; } = new(
        new(0f, 0.92f, 0f), new(0f, 1.6f, 0f),
        new(new(0.2f, 1.43f, 0f), new(0.26f, 1.12f, -0.02f), new(0.3f, 0.83f, 0.02f), -Vector3.UnitX),
        new(new(-0.2f, 1.43f, 0f), new(-0.26f, 1.12f, -0.02f), new(-0.3f, 0.83f, 0.02f), -Vector3.UnitX),
        new(new(0.09f, 0.92f, 0f), new(0.1f, 0.52f, 0.01f), new(0.11f, 0.12f, -0.02f), Vector3.UnitX),
        new(new(-0.09f, 0.92f, 0f), new(-0.1f, 0.52f, 0.01f), new(-0.11f, 0.12f, -0.02f), Vector3.UnitX),
        new(0.3f, 0.72f, 0.04f), Vector3.UnitZ, new(-0.3f, 0.72f, 0.04f), Vector3.UnitZ);

    // Refuses bad examples and lets good ones pass, before a measure is trusted.
    public static void Proven(string id)
    {
        Assert.True(!Faults(Standing, 0.8f, false).Any() && !Faults(Standing, 0f, false, bare: true).Any(),
            $"{id}: the measure refuses a figure that just stands");
        Pose elbow = Standing with { RightArm = Standing.RightArm with { End = new(-0.26f, 1.12f, -0.32f) } };
        Pose knee = Standing with { LeftLeg = Standing.LeftLeg with { End = new(0.1f, 0.52f, 0.4f) } };
        Pose body = Standing with { RightGrip = new(-0.3f, 1.2f, 0f), RightAlong = Vector3.UnitX };
        Pose ground = Standing with { RightAlong = -Vector3.UnitY };
        foreach (Pose bad in new[] { elbow, knee, body })
        {
            Assert.True(Faults(bad, 0.8f, false).Any(), $"{id}: the measure lets a bad pose pass");
        }

        Assert.True(Faults(ground, 1.2f, false).Any(), $"{id}: the measure lets a blade deep in the ground pass");
        Pose chest = Standing with { LeftArm = Standing.LeftArm with { End = new(0f, 1.2f, 0.02f) } };
        Assert.True(Faults(chest, 0f, false, bare: true).Any(), $"{id}: the measure lets a hand in the chest pass");
    }
}
