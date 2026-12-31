using Dream.Rendering.Contracts;
using OpenTK.Mathematics;

namespace Dream.Tests.Acceptance.Motion.Cloth;

/// <summary>
/// What the hanging cloth of one drawn figure does, read from the cloth joints of <see cref="HumanJoints"/>. Lengths are
/// world units.
/// </summary>
internal static class ClothMeasures
{
    /// <summary>The thigh and shin capsules of the contract.</summary>
    public static readonly HumanCollider[] Legs =
        [.. HumanJoints.Colliders.Where(c => HumanJoints.Names[c.Joint] is HumanJoints.ThighL or HumanJoints.ThighR
            or HumanJoints.ShinL or HumanJoints.ShinR)];

    public static HumanClothChain Chain(string name) => HumanJoints.ClothChains.Single(c => c.Name == name);

    /// <summary>The joints below the first one and the tip: the points that a chain's own turns can move.</summary>
    public static int Points(HumanClothChain chain) => chain.Joints.Length;

    /// <summary>Point <paramref name="index"/> of a chain in the world.</summary>
    public static Vector3 Point(Figure figure, HumanClothChain chain, int index)
    {
        (int joint, Vector3 rest) = PointAt(chain, index);
        return figure.Carried(HumanJoints.Names[joint], rest);
    }

    /// <summary>The first joint of a chain, which the body carries.</summary>
    public static Vector3 Top(Figure figure, HumanClothChain chain) => figure.At(HumanJoints.Names[chain.Joints[0]]);

    /// <summary>Where a point hangs from the chain's first joint. A lean of the trunk alone does not change it for cloth that hangs.</summary>
    public static Vector3 Hang(Figure figure, HumanClothChain chain, int index) => Point(figure, chain, index) - Top(figure, chain);

    /// <summary>Where the hem hangs, over the ground.</summary>
    public static Vector3 Hem(Figure figure, HumanClothChain chain) => Level(Hang(figure, chain, Points(chain) - 1));

    /// <summary>
    /// The way a point has left the place where it would be if the chain were a stiff part of the body that carries it,
    /// seen from the body. Zero for cloth that does not move by itself.
    /// </summary>
    public static Vector3 Own(Figure figure, HumanClothChain chain, int index)
    {
        (int joint, Vector3 rest) = PointAt(chain, index);
        int body = HumanJoints.Parents[chain.Joints[0]];
        return (InRig(figure, joint, rest) - InRig(figure, body, rest)) * Figure.Scale;
    }

    /// <summary>The farthest the hem gets from the place a stiff chain would have, compared with <paramref name="standing"/>.</summary>
    public static float Flex(IEnumerable<Figure> frames, Figure standing, HumanClothChain chain)
    {
        int hem = Points(chain) - 1;
        Vector3 before = Own(standing, chain, hem);
        return frames.Max(f => (Own(f, chain, hem) - before).Length);
    }

    /// <summary>The hem's mean place over the frames.</summary>
    public static Vector3 MeanHem(IReadOnlyCollection<Figure> frames, HumanClothChain chain) =>
        frames.Aggregate(Vector3.Zero, (sum, f) => sum + Hem(f, chain)) / frames.Count;

    /// <summary>How far behind its standing place the hem hangs while moving: against the travel, not the facing.</summary>
    public static float Trail(IReadOnlyCollection<Figure> standing, IReadOnlyCollection<Figure> moving, HumanClothChain chain, Vector3 travel) =>
        Vector3.Dot(MeanHem(moving, chain) - MeanHem(standing, chain), -travel.Normalized());

    /// <summary>How far past its later place the hem gets, in the direction <paramref name="onward"/>.</summary>
    public static float Overshoot(IEnumerable<Figure> frames, Vector3 later, HumanClothChain chain, Vector3 onward)
    {
        Vector3 direction = onward.Normalized();
        return frames.Max(f => Vector3.Dot(Hem(f, chain) - later, direction));
    }

    /// <summary>The farthest a value gets from where it was up to <paramref name="window"/> frames before.</summary>
    public static float Drift(IReadOnlyList<Vector3> values, int window)
    {
        float most = 0f;
        for (int start = 0; start < values.Count; start++)
        {
            for (int i = start + 1; i < values.Count && i <= start + window; i++)
            {
                most = MathF.Max(most, (values[i] - values[start]).Length);
            }
        }

        return most;
    }

    /// <summary>
    /// The most a cloth point moves in a second of these frames, and which one. A point is still when it keeps its place
    /// below its chain's first joint (cloth that hangs) or against the body (cloth held by springs), so breathing that
    /// carries the whole cloth is no movement of the cloth in either case.
    /// </summary>
    public static (float Moved, string Point) MostRestless(IReadOnlyList<Figure> frames, int window)
    {
        (float Moved, string Point) worst = (0f, "none");
        foreach (HumanClothChain chain in HumanJoints.ClothChains)
        {
            for (int i = 0; i < Points(chain); i++)
            {
                float moved = MathF.Min(
                    Drift([.. frames.Select(f => Hang(f, chain, i))], window),
                    Drift([.. frames.Select(f => Own(f, chain, i))], window));
                if (moved > worst.Moved) worst = (moved, $"{chain.Name} point {i + 1}");
            }
        }

        return worst;
    }

    // The part of a chain's first piece by its first joint rides the body: no cloth could take it out of a leg's way.
    private const float Fixed = .25f;

    /// <summary>
    /// How deep the deepest piece of any chain, as thick as the contract says, lies inside a leg capsule, and where; 0
    /// when all are outside.
    /// </summary>
    public static (float Depth, string Where) InsideLegs(Figure figure)
    {
        (float Depth, string Where) worst = (0f, "nowhere");
        foreach (HumanCollider leg in Legs)
        {
            string joint = HumanJoints.Names[leg.Joint];
            Vector3 a = figure.Carried(joint, leg.A), b = figure.Carried(joint, leg.B);
            foreach (HumanClothChain chain in HumanJoints.ClothChains)
            {
                Vector3 from = Vector3.Lerp(Top(figure, chain), Point(figure, chain, 0), Fixed);
                for (int i = 0; i < Points(chain); i++)
                {
                    Vector3 to = Point(figure, chain, i);
                    float depth = ((leg.Radius + chain.Radius) * Figure.Scale) - Distance(from, to, a, b);
                    if (depth > worst.Depth) worst = (depth, $"{chain.Name} piece {i + 1} in {joint}");
                    from = to;
                }
            }
        }

        return worst;
    }

    /// <summary>
    /// Red with the reason when a joint is not a finite number, or a cloth point lies farther from its chain's first joint
    /// than the chain is long, by more than a tenth and two pixels.
    /// </summary>
    public static string? Broken(Figure figure)
    {
        for (int j = 0; j < figure.Joints.Length; j++)
        {
            Matrix4 m = figure.Joints[j] * figure.Model;
            for (int row = 0; row < 4; row++)
            {
                for (int column = 0; column < 4; column++)
                {
                    if (!float.IsFinite(m[row, column])) return $"the joint {HumanJoints.Names[j]} is not finite";
                }
            }
        }

        foreach (HumanClothChain chain in HumanJoints.ClothChains)
        {
            float length = 0f;
            Vector3 from = HumanJoints.RestPositions[chain.Joints[0]];
            for (int i = 0; i < Points(chain); i++)
            {
                Vector3 to = PointAt(chain, i).At;
                length += (to - from).Length * Figure.Scale;
                from = to;
                float away = Hang(figure, chain, i).Length;
                if (away > (1.1f * length) + Figure.Visible)
                {
                    return $"{chain.Name} point {i + 1} lies {away:0.000} from the chain's first joint, the chain up to it is {length:0.000} long";
                }
            }
        }

        return null;
    }

    public static Vector3 Level(Vector3 v) => new(v.X, 0f, v.Z);

    /// <summary>The shortest distance between the segments p-q and a-b.</summary>
    public static float Distance(Vector3 p, Vector3 q, Vector3 a, Vector3 b)
    {
        Vector3 d = q - p, e = b - a, r = p - a;
        float dd = d.LengthSquared, ee = e.LengthSquared, de = Vector3.Dot(d, e), dr = Vector3.Dot(d, r), er = Vector3.Dot(e, r);
        float s = 0f, t;
        float denominator = (dd * ee) - (de * de);
        if (denominator > 1e-12f) s = Math.Clamp(((de * er) - (dr * ee)) / denominator, 0f, 1f);
        t = ee > 1e-12f ? ((de * s) + er) / ee : 0f;
        if (t < 0f || t > 1f)
        {
            t = Math.Clamp(t, 0f, 1f);
            s = dd > 1e-12f ? Math.Clamp(((de * t) - dr) / dd, 0f, 1f) : 0f;
        }

        return (p + (d * s) - (a + (e * t))).Length;
    }

    private static (int Joint, Vector3 At) PointAt(HumanClothChain chain, int index) => index + 1 < chain.Joints.Length
        ? (chain.Joints[index + 1], HumanJoints.RestPositions[chain.Joints[index + 1]])
        : (chain.Joints[^1], chain.Tip);

    private static Vector3 InRig(Figure figure, int joint, Vector3 rest) =>
        Vector3.TransformPosition(rest - HumanJoints.RestPositions[joint], figure.Joints[joint]);
}
