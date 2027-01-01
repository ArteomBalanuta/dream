using Dream.Rendering.Contracts;
using OpenTK.Mathematics;

namespace Dream.Rendering.Animation;

// The points of the rig's cloth chains, one for each joint and one for each tip, and what holds them together.
// The points of a chain follow one another, from the pinned one down.
internal static class ClothLayout
{
    // How much wider than the rig's capsules the body is for a cloak, just past the outermost greave, and for a skirt.
    private const float CloakWider = .09f, SkirtWider = .02f;

    // The share of a link at its upper end that rides on what carries it.
    private const float UpperEnd = .25f;

    // How far the panels of a skirt may part, of their distance at rest.
    private const float SkirtParts = 2.2f;

    public static readonly int Count = HumanJoints.ClothChains.Sum(chain => chain.Joints.Length + 1);
    public static readonly int ColliderCount = HumanJoints.Colliders.Length;

    // The joint each point belongs to, -1 for a tip; the point above it in its chain, -1 for the one that is pinned.
    public static readonly int[] Joint = new int[Count];
    public static readonly int[] Above = new int[Count];

    // The body joint the point's rest place goes with, and that place in rig space.
    public static readonly int[] Body = new int[Count];
    public static readonly Vector3[] Rest = new Vector3[Count];

    public static readonly float[] Length = new float[Count];
    public static readonly float[] SwingCos = new float[Count];
    public static readonly float[] SwingSin = new float[Count];

    // Whether the point hangs on the cloak.
    public static readonly bool[] Cloak = new bool[Count];

    // The way a chain lies from the middle of the body, level, at rest: where cloth goes when a leg comes through.
    public static readonly Vector3[] Outward = new Vector3[Count];

    // For each point and collider the distance the link that ends in the point is kept at; 0 for none.
    public static readonly float[] Distance = new float[Count * ColliderCount];

    // Points of neighbouring chains at one height and their distance at rest.
    public static readonly (int A, int B, float Length, float Most)[] Links;

    static ClothLayout()
    {
        Dictionary<string, int> first = new(StringComparer.Ordinal);
        int point = 0;
        foreach (HumanClothChain chain in HumanJoints.ClothChains)
        {
            first[chain.Name] = point;
            float wider = chain.Name.StartsWith("cloak", StringComparison.Ordinal) ? CloakWider
                : chain.Name.StartsWith("skirt", StringComparison.Ordinal) ? SkirtWider
                : -1f;
            Vector3 top = HumanJoints.RestPositions[chain.Joints[0]];
            Vector3 outward = new Vector3(top.X, 0f, top.Z).Normalized();
            for (int i = 0; i <= chain.Joints.Length; i++, point++)
            {
                bool tip = i == chain.Joints.Length;
                Joint[point] = tip ? -1 : chain.Joints[i];
                Above[point] = i == 0 ? -1 : point - 1;
                Body[point] = HumanJoints.Parents[chain.Joints[0]];
                Rest[point] = tip ? chain.Tip : HumanJoints.RestPositions[chain.Joints[i]];
                Length[point] = i == 0 ? 0f : (Rest[point] - Rest[point - 1]).Length;
                Outward[point] = outward;
                Cloak[point] = wider == CloakWider;
                (SwingSin[point], SwingCos[point]) = MathF.SinCos(MathHelper.DegreesToRadians(chain.SwingDegrees));
                for (int c = 0; c < ColliderCount && i > 0 && wider >= 0f; c++)
                {
                    HumanCollider collider = HumanJoints.Colliders[c];

                    // Never further than at rest: cloth that hangs still is not pushed.
                    float rest = Between(Rest[point - 1], Rest[point], collider.A, collider.B, out _).Length;
                    Distance[(point * ColliderCount) + c] = MathF.Min(collider.Radius + wider, rest - 1e-4f);
                }
            }
        }

        List<(int, int, float, float)> links = [];
        foreach ((string a, string b) in ((string, string)[])
            [
                ("cloak", "cloak-l"), ("cloak", "cloak-r"),
                ("skirt-front", "skirt-side-l"), ("skirt-front", "skirt-side-r"),
                ("skirt-back", "skirt-side-l"), ("skirt-back", "skirt-side-r"),
            ])
        {
            int points = HumanJoints.ClothChains.First(chain => chain.Name == a).Joints.Length + 1;
            for (int i = 1; i < points; i++)
            {
                float rest = (Rest[first[a] + i] - Rest[first[b] + i]).Length;

                // The cloak is one sheet. Skirt panels may part, or a thigh that lifts the front one drags the others.
                links.Add((first[a] + i, first[b] + i, rest, a == "cloak" ? rest : SkirtParts * rest));
            }
        }

        Links = [.. links];
    }

    public static Vector3 Nearest(Vector3 point, Vector3 a, Vector3 b)
    {
        Vector3 along = b - a;
        return a + (Math.Clamp(Vector3.Dot(point - a, along) / along.LengthSquared, 0f, 1f) * along);
    }

    // The shortest way from the line a-b to a link of cloth, and the share of the link down to where it starts. The
    // upper end of a link rides on what carries it and does not count.
    public static Vector3 Between(Vector3 above, Vector3 point, Vector3 a, Vector3 b, out float share)
    {
        Vector3 piece = point - above, line = b - a, apart = above - a;
        float pieces = Vector3.Dot(piece, piece), lines = Vector3.Dot(line, line), both = Vector3.Dot(piece, line);
        float alongPiece = Vector3.Dot(piece, apart), alongLine = Vector3.Dot(line, apart);
        float across = (pieces * lines) - (both * both);
        share = across > 1e-8f ? Math.Clamp(((both * alongLine) - (alongPiece * lines)) / across, UpperEnd, 1f) : 1f;
        float part = Math.Clamp(((both * share) + alongLine) / lines, 0f, 1f);
        share = Math.Clamp(((both * part) - alongPiece) / MathF.Max(pieces, 1e-8f), UpperEnd, 1f);
        return above + (piece * share) - (a + (line * part));
    }
}
