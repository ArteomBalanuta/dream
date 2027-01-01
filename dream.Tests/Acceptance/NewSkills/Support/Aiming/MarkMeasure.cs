using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills.Support.Aiming;

// What a picture gained on a patch of ground: the share of its points that changed, and how their colour changed on average.
internal readonly record struct Mark(float Share, Vector3 Colour);

// Measures a ground mark between pictures of one camera. It does not know how a mark looks: a disc, a ring, a cross and
// a decal all count.
internal static class MarkMeasure
{
    // How far a channel has to move for a point to count as changed. Own reading: well above rounding of a picture.
    private const float Changed = 0.04f;

    // The share of the patch a mark has to cover. Own reading, lenient: a ring 10 cm wide around the strike covers about
    // 7 %, and on the base a patch without a mark changes by at most about 2 %.
    private const float SmallestShare = 0.04f;

    // How much more the patch has to change than the same patch well beside the place, so that a tint over the whole
    // picture is no mark. Own reading.
    private const float OverControl = 1.5f;

    // Two marks differ by this much mean colour, or by this factor in share. Own reading, lenient.
    private const float OtherColour = 0.05f;
    private const float OtherShare = 1.5f;

    // Points spread over a disc on the ground, a fifth of a metre apart.
    public static List<Vector3> Disc(Vector3 centre, float radius)
    {
        const float Apart = 0.2f;
        List<Vector3> points = [];
        int steps = (int)MathF.Ceiling(radius / Apart);
        for (int x = -steps; x <= steps; x++)
        {
            for (int z = -steps; z <= steps; z++)
            {
                Vector3 offset = new(x * Apart, 0.02f, z * Apart);
                if (offset.Xz.Length <= radius)
                {
                    points.Add(centre + offset);
                }
            }
        }

        return points;
    }

    // without: pictures of the same view without a mark; a point that already moves between them (grass, a figure) is
    // left out. pixels: where the points of the patch are in the pictures; those outside are left out.
    public static Mark Read(IReadOnlyList<Shot> without, Shot with, IEnumerable<Vector2> pixels)
    {
        int looked = 0;
        int changed = 0;
        Vector3 colour = Vector3.Zero;
        foreach (Vector2 pixel in pixels)
        {
            int x = (int)MathF.Floor(pixel.X);
            int y = (int)MathF.Floor(pixel.Y);
            if (x < 0 || y < 0 || x >= with.Width || y >= with.Height
                || without.Skip(1).Any(other => Moved(without[0][x, y], other[x, y])))
            {
                continue;
            }

            looked++;
            if (without.All(one => Moved(one[x, y], with[x, y])))
            {
                changed++;
                colour += with[x, y] - without[^1][x, y];
            }
        }

        return looked == 0 ? default : new Mark((float)changed / looked, changed == 0 ? Vector3.Zero : colour / changed);
    }

    public static bool Drawn(Mark at, Mark beside) => at.Share >= SmallestShare && at.Share > beside.Share * OverControl;

    public static bool Differ(Mark one, Mark other) =>
        (one.Colour - other.Colour).Length > OtherColour
        || MathF.Max(one.Share, other.Share) > MathF.Min(one.Share, other.Share) * OtherShare;

    // The measures on made-up pictures: they accept a mark and refuse none, a tint over everything and the same mark
    // twice.
    public static void ProveOnExamples(string id)
    {
        Shot bare = Made(_ => new Vector3(0.3f, 0.4f, 0.2f));
        Shot marked = Made(x => x < 20 ? new Vector3(0.3f, 0.7f, 0.2f) : new Vector3(0.3f, 0.4f, 0.2f));
        Shot refused = Made(x => x < 20 ? new Vector3(0.8f, 0.2f, 0.2f) : new Vector3(0.3f, 0.4f, 0.2f));
        Shot tinted = Made(_ => new Vector3(0.3f, 0.7f, 0.2f));
        IEnumerable<Vector2> left = Enumerable.Range(0, 40).Select(x => new Vector2(x, 0));
        IEnumerable<Vector2> right = Enumerable.Range(60, 40).Select(x => new Vector2(x, 0));

        Assert.True(Drawn(Read([bare, bare], marked, left), Read([bare, bare], marked, right)), $"{id}: the measure refuses a good mark");
        Assert.False(Drawn(Read([bare, bare], bare, left), Read([bare, bare], bare, right)), $"{id}: the measure accepts no mark");
        Assert.False(Drawn(Read([bare, bare], tinted, left), Read([bare, bare], tinted, right)), $"{id}: the measure accepts a tint over everything");
        Assert.False(Drawn(Read([bare, marked], marked, left), Read([bare, marked], marked, right)), $"{id}: the measure accepts what moved by itself");
        Assert.True(Differ(Read([bare], marked, left), Read([bare], refused, left)), $"{id}: the measure sees no difference between two colours");
        Assert.False(Differ(Read([bare], marked, left), Read([bare], marked, left)), $"{id}: the measure sees a difference in one mark");
    }

    private static bool Moved(Vector3 one, Vector3 other) =>
        MathF.Abs(one.X - other.X) > Changed || MathF.Abs(one.Y - other.Y) > Changed || MathF.Abs(one.Z - other.Z) > Changed;

    private static Shot Made(Func<int, Vector3> colour)
    {
        float[] rgb = [.. Enumerable.Range(0, 100).SelectMany(x => new[] { colour(x).X, colour(x).Y, colour(x).Z })];
        return new Shot(100, 1, rgb);
    }
}
