using System.Numerics;

namespace Dream.Tests.Acceptance.WorldLook.Places;

// The paint of a model beside its inner corners, against the paint of the same wall face away from them. An inner
// corner is where another upright face rises in front of an upright face at a right angle or near it.
internal static class InnerCorners
{
    // Metres from the corner: close to it, half way, and out on the open wall.
    private const float Close = 0.08f;
    private const float Half = 0.2f;
    private const float Open = 0.35f;

    // How much darker a band is than the open wall of the same face: the median face, each by its area, so that one
    // face with a door or a beam in a band does not decide.
    internal sealed record Result(int Faces, float CloseDarkening, float HalfDarkening);

    // "Darker" and "soft": the author's own lenient reading. Five percent can be seen, and the half-way band lies
    // between the corner and the open wall (two percent of slack for the paint's own grain).
    public static bool SoftlyDarker(Result r) =>
        r.Faces > 0 && r.CloseDarkening >= 0.05f && r.HalfDarkening >= -0.02f && r.HalfDarkening <= r.CloseDarkening + 0.02f;

    public static Result Measure(IReadOnlyList<ModelFile.Triangle> model)
    {
        List<ModelFile.Triangle> upright = [.. model.Where(t => t.Area > 1e-5f && MathF.Abs(t.Normal.Y) < 0.3f)];
        List<(float Darkening, float Area)> close = [], half = [];
        foreach (var face in upright.GroupBy(Plane))
        {
            Vector3 normal = face.First().Normal;
            float offset = Vector3.Dot(normal, face.First().A);

            // Only what stands in front of this face and crosses it at a wide angle can make a corner on it.
            ModelFile.Triangle[] others =
            [
                .. upright.Where(t => MathF.Abs(Vector3.Dot(t.Normal, normal)) < 0.5f
                    && new[] { t.A, t.B, t.C }.Max(v => Vector3.Dot(normal, v) - offset) > 0.03f
                    && new[] { t.A, t.B, t.C }.Min(v => Vector3.Dot(normal, v) - offset) < 0.03f)
            ];
            if (others.Length == 0)
            {
                continue;
            }

            float[] sum = new float[3];
            int[] count = new int[3];
            foreach (ModelFile.Triangle t in face)
            {
                // Samples about 4 cm apart.
                int n = Math.Clamp((int)(MathF.Sqrt(t.Area) / 0.04f), 2, 40);
                for (int i = 0; i < n; i++)
                {
                    for (int j = 0; j < n - i; j++)
                    {
                        float u = (i + (1f / 3f)) / n;
                        float v = (j + (1f / 3f)) / n;
                        Vector3 point = t.At(u, v) + (normal * 0.01f);
                        float nearest = others.Min(o => Distance(point, o));
                        int band = nearest <= Close ? 0 : nearest <= Half ? 1 : nearest >= Open ? 2 : -1;
                        if (band < 0)
                        {
                            continue;
                        }

                        Vector3 colour = t.Colour(u, v);
                        sum[band] += (0.2126f * colour.X) + (0.7152f * colour.Y) + (0.0722f * colour.Z);
                        count[band]++;
                    }
                }
            }

            if (count[0] < 5 || count[2] < 5 || sum[2] <= 0f)
            {
                continue;
            }

            float open = sum[2] / count[2];
            float area = face.Sum(t => t.Area);
            close.Add((1f - (sum[0] / count[0] / open), area));
            if (count[1] >= 5)
            {
                half.Add((1f - (sum[1] / count[1] / open), area));
            }
        }

        return new Result(close.Count, Median(close), Median(half));
    }

    private static float Median(List<(float Darkening, float Area)> faces)
    {
        float left = faces.Sum(f => f.Area) / 2f;
        foreach ((float darkening, float area) in faces.OrderBy(f => f.Darkening))
        {
            left -= area;
            if (left <= 0f)
            {
                return darkening;
            }
        }

        return 0f;
    }

    private static (int, int, int, int) Plane(ModelFile.Triangle t)
    {
        Vector3 n = t.Normal;
        return ((int)MathF.Round(n.X * 20f), (int)MathF.Round(n.Y * 20f), (int)MathF.Round(n.Z * 20f),
            (int)MathF.Round(Vector3.Dot(n, t.A) * 100f));
    }

    // From a point to the nearest point of a triangle (Ericson, Real-Time Collision Detection, 5.1.5).
    private static float Distance(Vector3 p, ModelFile.Triangle t)
    {
        Vector3 ab = t.B - t.A, ac = t.C - t.A, ap = p - t.A;
        float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
        if (d1 <= 0f && d2 <= 0f)
        {
            return ap.Length();
        }

        Vector3 bp = p - t.B;
        float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
        if (d3 >= 0f && d4 <= d3)
        {
            return bp.Length();
        }

        float vc = (d1 * d4) - (d3 * d2);
        if (vc <= 0f && d1 >= 0f && d3 <= 0f)
        {
            return (ap - (ab * (d1 / (d1 - d3)))).Length();
        }

        Vector3 cp = p - t.C;
        float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
        if (d6 >= 0f && d5 <= d6)
        {
            return cp.Length();
        }

        float vb = (d5 * d2) - (d1 * d6);
        if (vb <= 0f && d2 >= 0f && d6 <= 0f)
        {
            return (ap - (ac * (d2 / (d2 - d6)))).Length();
        }

        float va = (d3 * d6) - (d5 * d4);
        if (va <= 0f && d4 - d3 >= 0f && d5 - d6 >= 0f)
        {
            return (bp - ((t.C - t.B) * ((d4 - d3) / (d4 - d3 + (d5 - d6))))).Length();
        }

        float denominator = 1f / (va + vb + vc);
        return (ap - (ab * (vb * denominator)) - (ac * (vc * denominator))).Length();
    }
}
