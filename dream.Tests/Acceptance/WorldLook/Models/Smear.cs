using System.Numerics;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Models;

internal enum HousePart
{
    Wall,
    Roof,
    Timber,
}

// Whether a texture is smeared, measured on the triangles: at each one the texels per metre along the two axes of the
// mapping on the surface (the largest and the smallest density in any direction).
internal static class Smear
{
    // The requirement's bars: the two densities within a factor of 2 of each other on 95 % of the area.
    public const float MaxStretch = 2f;
    public const double MinShare = 0.95;

    // A timber is a separate long, thin piece of the mesh: author's reading, any beam, post, rail or pole up to
    // 0.25 m thick and three times as long as it is wide.
    private const float TimberThickness = 0.25f;
    private const float TimberSlenderness = 3f;

    public static void AssertNotSmeared(string id, string what, IReadOnlyList<(string Name, IReadOnlyList<ModelFace> Faces)> models)
    {
        Assert.True(models.Count > 0, $"{id}: looked for models with {what}, found 0");
        var bad = new List<string>();
        foreach ((string name, IReadOnlyList<ModelFace> faces) in models)
        {
            Assert.True(faces.Count > 0, $"{id}: looked for {what} in {name}, found no surface");
            double share = SharpShare(faces);
            if (share < MinShare)
            {
                bad.Add($"{name} {share:P0}");
            }
        }

        Assert.True(bad.Count == 0,
            $"{id}: looked for {what} with texel densities within {MaxStretch}:1 of each other on {MinShare:P0} of the area, "
            + $"measured too little on: {string.Join(", ", bad)}");
    }

    // The share of the area whose two densities are within MaxStretch. No texture or a collapsed mapping is smeared.
    public static double SharpShare(IReadOnlyList<ModelFace> faces)
    {
        double sharp = 0;
        double all = 0;
        foreach (ModelFace face in faces)
        {
            double area = face.Area;
            all += area;
            (double high, double low) = Densities(face);
            if (low > 0 && high <= low * (MaxStretch + 0.001))
            {
                sharp += area;
            }
        }

        return all > 0 ? sharp / all : 0;
    }

    public static (double High, double Low) Densities(in ModelFace face)
    {
        Vector3 e1 = face.B - face.A;
        Vector3 e2 = face.C - face.A;
        Vector3 cross = Vector3.Cross(e1, e2);
        if (face.Surface.Texels == null || cross.Length() < 1e-9f || e1.Length() < 1e-6f)
        {
            return (0, 0);
        }

        // The triangle in its own flat frame, and its texture edges in texels: the map between them is the Jacobian.
        Vector3 x = Vector3.Normalize(e1);
        Vector3 y = Vector3.Normalize(Vector3.Cross(cross, x));
        double x1 = Vector3.Dot(e1, x), x2 = Vector3.Dot(e2, x), y2 = Vector3.Dot(e2, y);
        var size = new Vector2(face.Surface.Width, face.Surface.Height);
        Vector2 t1 = (face.UvB - face.UvA) * size;
        Vector2 t2 = (face.UvC - face.UvA) * size;
        double a = t1.X / x1;
        double b = (t2.X - (a * x2)) / y2;
        double c = t1.Y / x1;
        double d = (t2.Y - (c * x2)) / y2;

        double sum = (a * a) + (b * b) + (c * c) + (d * d);
        double det = (a * d) - (b * c);
        double root = Math.Sqrt(Math.Max(0, (sum * sum) - (4 * det * det)));
        double high = Math.Sqrt((sum + root) / 2);
        return (high, high > 0 ? Math.Abs(det) / high : 0);
    }

    // The faces of a house that are wall, roof or timber, told apart by shape as the files name no parts: timber by the
    // piece it belongs to; of the rest, walls stand upright above the ground and roofs slope above 0.3 of the height.
    public static IReadOnlyList<ModelFace> Of(ModelSoup house, HousePart part)
    {
        if (house.Faces.Count == 0)
        {
            return [];
        }

        float top = house.Faces.Max(f => Math.Max(f.A.Y, Math.Max(f.B.Y, f.C.Y)));
        var picked = new List<ModelFace>();
        foreach (List<ModelFace> piece in Pieces(house.Faces))
        {
            bool timber = IsTimber(piece);
            if (part == HousePart.Timber)
            {
                if (timber)
                {
                    picked.AddRange(piece);
                }

                continue;
            }

            if (timber)
            {
                continue;
            }

            picked.AddRange(piece.Where(f => part == HousePart.Wall
                ? MathF.Abs(f.Normal.Y) < 0.3f && f.Centre.Y > 0f
                : f.Normal.Y is > 0.3f and < 0.97f && f.Centre.Y > 0.3f * top));
        }

        return picked;
    }

    // The separate pieces of a mesh: triangles that share a corner position belong together.
    public static List<List<ModelFace>> Pieces(IReadOnlyList<ModelFace> faces)
    {
        var parent = new List<int>();
        var vertex = new Dictionary<(int, int, int), int>();

        int Find(int i)
        {
            while (parent[i] != i)
            {
                i = parent[i] = parent[parent[i]];
            }

            return i;
        }

        int Id(Vector3 p)
        {
            var key = ((int)MathF.Round(p.X * 10000), (int)MathF.Round(p.Y * 10000), (int)MathF.Round(p.Z * 10000));
            if (!vertex.TryGetValue(key, out int id))
            {
                vertex[key] = id = parent.Count;
                parent.Add(id);
            }

            return id;
        }

        var corners = new List<int>(faces.Count);
        foreach (ModelFace face in faces)
        {
            int a = Id(face.A), b = Id(face.B), c = Id(face.C);
            parent[Find(b)] = Find(a);
            parent[Find(c)] = Find(a);
            corners.Add(a);
        }

        return faces.Select((face, i) => (face, root: Find(corners[i])))
            .GroupBy(x => x.root, x => x.face)
            .Select(g => g.ToList())
            .ToList();
    }

    public static bool IsTimber(IReadOnlyList<ModelFace> piece)
    {
        Vector3[] points = piece.SelectMany(f => new[] { f.A, f.B, f.C }).Distinct().ToArray();
        Vector3 mean = points.Aggregate(Vector3.Zero, (s, p) => s + p) / points.Length;
        float[] extents = PrincipalAxes(points, mean)
            .Select(axis => points.Max(p => Vector3.Dot(p - mean, axis)) - points.Min(p => Vector3.Dot(p - mean, axis)))
            .OrderByDescending(e => e)
            .ToArray();
        return extents[1] <= TimberThickness && extents[0] >= TimberSlenderness * extents[1];
    }

    // The axes of a point cloud by Jacobi rotation of its covariance.
    private static Vector3[] PrincipalAxes(Vector3[] points, Vector3 mean)
    {
        var m = new double[3, 3];
        var v = new double[3, 3] { { 1, 0, 0 }, { 0, 1, 0 }, { 0, 0, 1 } };
        foreach (Vector3 point in points)
        {
            Vector3 d = point - mean;
            double[] c = [d.X, d.Y, d.Z];
            for (int i = 0; i < 3; i++)
            {
                for (int j = 0; j < 3; j++)
                {
                    m[i, j] += c[i] * c[j];
                }
            }
        }

        for (int sweep = 0; sweep < 12; sweep++)
        {
            foreach ((int p, int q) in new[] { (0, 1), (0, 2), (1, 2) })
            {
                if (Math.Abs(m[p, q]) < 1e-12)
                {
                    continue;
                }

                double angle = 0.5 * Math.Atan2(2 * m[p, q], m[q, q] - m[p, p]);
                double cos = Math.Cos(angle), sin = Math.Sin(angle);
                for (int k = 0; k < 3; k++)
                {
                    (m[k, p], m[k, q]) = ((cos * m[k, p]) - (sin * m[k, q]), (sin * m[k, p]) + (cos * m[k, q]));
                }

                for (int k = 0; k < 3; k++)
                {
                    (m[p, k], m[q, k]) = ((cos * m[p, k]) - (sin * m[q, k]), (sin * m[p, k]) + (cos * m[q, k]));
                    (v[k, p], v[k, q]) = ((cos * v[k, p]) - (sin * v[k, q]), (sin * v[k, p]) + (cos * v[k, q]));
                }
            }
        }

        return Enumerable.Range(0, 3).Select(i => new Vector3((float)v[0, i], (float)v[1, i], (float)v[2, i])).ToArray();
    }
}
