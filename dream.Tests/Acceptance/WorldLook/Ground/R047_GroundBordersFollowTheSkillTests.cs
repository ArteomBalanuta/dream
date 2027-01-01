using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Ground;

// The measurable rules of the skill blending-dream-terrain-materials: borders between materials are irregular and
// blended, and there is no seam at tile edges.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R047_GroundBordersFollowTheSkillTests
{
    // Own bars, from pieces of the base's grass-to-dirt borders and from the same pixels cut straight at the cell edge:
    // the cut strays 8 mm and takes 62 mm (the smoothing alone), the painted border strays 67 mm and takes 125 mm. A
    // border that only follows the grid does not stray at all; the skill blends within 0.35 m of the edge.
    private const double WanderBar = 0.03;
    private const double BlendBar = 0.09;
    private const double SeamBar = 1.35;

    // Wander: how far the border strays from the cell edge, which is the middle of every row (root mean square, metres).
    // Blend: how far it is from a quarter to three quarters of the way across, with every row laid on its own place.
    private static (double Wander, double Blend) Measure(Border border)
    {
        int width = border.Pieces[0][0].Length, side = width / 6, edge = width / 2;
        List<int> places = [];
        List<double[]> profiles = [];
        foreach (Vector3[][] piece in border.Pieces)
        {
            float from = Border.Side(piece, last: false), way = Border.Side(piece, last: true) - from;
            for (int v = 0; v < piece.Length; v++)
            {
                // Seven rows and three samples together, against the grain of the tiles.
                double[] t = [.. Enumerable.Range(0, width).Select(u => (piece
                    .Take(Math.Min(v + 4, piece.Length)).Skip(Math.Max(v - 3, 0))
                    .Average(row => (double)row.Take(Math.Min(u + 2, width)).Skip(Math.Max(u - 1, 0)).Average(Border.Redness)) - from) / way)];

                // The place that splits the row best into a low and a high part.
                places.Add(Enumerable.Range(side, width - (2 * side))
                    .MinBy(p => t.Select((value, u) => u < p ? value * value : (1 - value) * (1 - value)).Sum()));
                profiles.Add(t);
            }
        }

        double wander = Math.Sqrt(places.Average(p => (p - edge) * (double)(p - edge))) * border.Step;
        int reach = width / 3;
        double[] aligned = [.. Enumerable.Range(-reach, (2 * reach) + 1).Select(offset => profiles
            .Select((t, i) => t[Math.Clamp(places[i] + offset, 0, width - 1)]).Average())];
        int quarter = Array.FindIndex(aligned, a => a >= 0.25), most = Array.FindIndex(aligned, a => a >= 0.75);
        return (wander, quarter < 0 || most < 0 ? 0 : Math.Max(most - quarter, 0) * border.Step);
    }

    // The mean step of brightness across the lines where tiles meet, against the mean step elsewhere.
    private static double Seam(Vector3[][] rows, float step, float firstX)
    {
        double atEdge = 0, elsewhere = 0;
        int edges = 0, others = 0;
        foreach (Vector3[] row in rows)
        {
            for (int u = 0; u + 1 < row.Length; u++)
            {
                double jump = Math.Abs(Shot.Luma(row[u + 1]) - Shot.Luma(row[u]));
                bool edge = MathF.Floor(firstX + (u * step)) != MathF.Floor(firstX + ((u + 1) * step));
                (atEdge, edges) = edge ? (atEdge + jump, edges + 1) : (atEdge, edges);
                (elsewhere, others) = edge ? (elsewhere, others) : (elsewhere + jump, others + 1);
            }
        }

        return edges == 0 || elsewhere == 0 ? 0 : (atEdge / edges) / (elsewhere / others);
    }

    // Pebbled grass and dirt of the base tiles' colours, meeting at the middle cell edge or around it.
    private static Border MadeUp(bool wanders, float blend)
    {
        Random random = new(1);
        const float Step = 1f / 32f;
        Vector3[][] rows = new Vector3[80][];
        for (int v = 0; v < rows.Length; v++)
        {
            float middle = 0.75f + (wanders ? 0.12f * MathF.Sin(v / 7f) : 0f);
            rows[v] = [.. Enumerable.Range(0, 49).Select(u =>
            {
                float t = blend <= 0f ? (u < 24 ? 0f : 1f) : Math.Clamp(((u * Step - middle) / blend) + 0.5f, 0f, 1f);
                Vector3 colour = Vector3.Lerp(new(0.158f, 0.171f, 0.138f), new(0.224f, 0.199f, 0.177f), t);
                return colour * (0.6f + (0.8f * (float)random.NextDouble()));
            })];
        }

        return new Border("made up", Step, [rows]);
    }

    [WorldLookFact("R047")]
    public void The_Measures_Take_A_Wandering_Blend_And_Refuse_A_Straight_Cut_And_A_Seam()
    {
        (double wander, double blend) = Measure(MadeUp(wanders: true, blend: 0.3f));
        Assert.True(wander >= WanderBar && blend >= BlendBar, $"R047: looked for a good border to be taken, measured wander {wander:0.000} m, blend {blend:0.000} m");
        (double straight, double hard) = Measure(MadeUp(wanders: false, blend: 0f));
        Assert.True(straight < WanderBar && hard < BlendBar, $"R047: looked for a straight cut to be refused, measured wander {straight:0.000} m, blend {hard:0.000} m");

        Random random = new(2);
        Vector3[][] smooth = [.. Enumerable.Range(0, 40).Select(_ => Enumerable.Range(0, 81).Select(_ => new Vector3(0.2f + (0.02f * (float)random.NextDouble()))).ToArray())];
        Vector3[][] seamed = [.. smooth.Select(row => row.Select((c, u) => c + new Vector3((u / 32) % 2 == 0 ? 0f : 0.05f)).ToArray())];
        Assert.True(Seam(smooth, 1f / 32f, 0f) <= SeamBar, $"R047: looked for ground without seams to be taken, measured {Seam(smooth, 1f / 32f, 0f):0.00}");
        Assert.True(Seam(seamed, 1f / 32f, 0f) > SeamBar, $"R047: looked for a seam to be refused, measured {Seam(seamed, 1f / 32f, 0f):0.00}");
    }

    [WorldLookFact("R047")]
    public void Borders_Between_Materials_Are_Irregular_And_Blended()
    {
        IReadOnlyList<Border> borders = GroundPictures.Views.Borders;
        Assert.True(borders.Count > 0, "R047: looked for a border between grass and another floor, found none");
        var measured = borders.Select(Measure).ToList();
        double wander = measured.Average(m => m.Wander), blend = measured.Average(m => m.Blend);
        Assert.True(wander >= WanderBar && blend >= BlendBar,
            $"R047: looked for irregular, blended borders (wander >= {WanderBar} m, blend >= {BlendBar} m), measured wander {wander:0.000} m, blend {blend:0.000} m over {string.Join("; ", borders.Select(x => x.Name))}");
    }

    [WorldLookFact("R047")]
    public void Tile_Edges_Show_No_Seam()
    {
        Vector3[][] plain = GroundPictures.Views.Plain;
        Assert.True(plain.Length > 0, "R047: looked for 3 m by 3 m of grass, found none");

        // The plain piece starts a quarter of a metre into a cell.
        double seam = Seam(plain, GroundPictures.Views.PlainStep, 0.25f);
        Assert.True(seam <= SeamBar, $"R047: looked for no seam at tile edges (step there <= {SeamBar} of elsewhere), measured {seam:0.00}");
    }
}
