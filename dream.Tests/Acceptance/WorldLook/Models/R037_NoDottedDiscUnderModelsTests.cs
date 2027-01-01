using System.Numerics;
using SixLabors.ImageSharp.PixelFormats;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Models;

// R037: no dotted black disc is drawn under a prop. Looked for in every shipped prop, flora and stone model: a flat,
// dark, holed, round patch of texture lying at the foot.
public class R037_NoDottedDiscUnderModelsTests
{
    // Author's readings, lenient on the side of "not a disc".
    private const float FootHeight = 0.1f;      // lies within 10 cm of the ground
    private const float Flatness = 0.02f;       // no thicker than 2 cm
    private const float Dark = 0.1f;            // mean linear albedo at most 0.1 (the shipped discs: base factor 0.05 and 0.11)
    private const float MinCoverage = 0.05f;    // some of it drawn
    private const float MaxCoverage = 0.95f;    // and some of it holes: that is what makes it dotted
    private const float Round = 0.9f;           // nine tenths inside the ellipse of its bounds (a square: 0.79)
    private const int Grid = 96;

    [WorldLookFact("R037")]
    public void NoShippedModelHasADottedDarkDiscAtItsFoot()
    {
        List<ModelSoup> models =
        [
            .. ShippedModels.Load("R037", "props"),
            .. ShippedModels.Load("R037", "ground/flora"),
            .. ShippedModels.Load("R037", "ground/stone"),
        ];

        string[] bad = models.Where(HasDottedDisc).Select(m => m.Name).ToArray();

        Assert.True(bad.Length == 0,
            $"R037: looked for a flat, dark, dotted disc at the foot of {models.Count} models, found one on {bad.Length}: "
            + string.Join(", ", bad));
    }

    [WorldLookFact("R037")]
    public void TheMeasureFindsADottedDiscAndNothingElse()
    {
        ModelSurface dotted = ModelSurface.Painted(64, (x, y) => new Rgba32(150, 130, 110, InRound(x, y) && (x + y) % 3 != 0 ? (byte)255 : (byte)0), cutout: true, factor: 0.05f);
        ModelSurface square = ModelSurface.Painted(64, (x, y) => new Rgba32(150, 130, 110, (x + y) % 3 != 0 ? (byte)255 : (byte)0), cutout: true, factor: 0.05f);
        ModelSurface pale = ModelSurface.Painted(64, (x, y) => new Rgba32(200, 190, 170, InRound(x, y) && (x + y) % 3 != 0 ? (byte)255 : (byte)0), cutout: true);

        Assert.True(HasDottedDisc(Crate("disc", dotted)), "R037: the measure missed a made-up dotted disc");
        Assert.False(HasDottedDisc(new ModelSoup("bare").Box(new(-0.3f, 0f, -0.3f), new(0.3f, 0.6f, 0.3f))), "R037: the measure saw a disc under a bare crate");
        Assert.False(HasDottedDisc(Crate("square leaves", square)), "R037: the measure took a square patch for a disc");
        Assert.False(HasDottedDisc(Crate("pale petals", pale)), "R037: the measure took a pale patch for a black disc");
    }

    private static bool InRound(int x, int y) => ((x - 31.5f) * (x - 31.5f)) + ((y - 31.5f) * (y - 31.5f)) <= 31f * 31f;

    // A crate standing on a flat square whose texture decides what shows.
    private static ModelSoup Crate(string name, ModelSurface ground) => new ModelSoup(name)
        .Box(new(-0.3f, 0f, -0.3f), new(0.3f, 0.6f, 0.3f))
        .Side(new(-0.5f, 0.02f, 0.5f), new(1f, 0f, 0f), new(0f, 0f, -1f), ground, 64f, 64f);

    private static bool HasDottedDisc(ModelSoup model)
    {
        var all = model.Faces.SelectMany(f => new[] { f.A, f.B, f.C }).ToList();
        float ground = MathF.Max(0f, all.Min(p => p.Y));
        var lying = model.Faces.Where(f => f.Surface.Cutout
            && MathF.Max(f.A.Y, MathF.Max(f.B.Y, f.C.Y)) - MathF.Min(f.A.Y, MathF.Min(f.B.Y, f.C.Y)) <= Flatness
            && MathF.Abs(f.Centre.Y - ground) <= FootHeight);
        return lying.GroupBy(f => f.Surface).Any(g => IsDottedDisc(g.ToList()));
    }

    // Draws the patch from above onto a grid and measures what the alpha test leaves.
    private static bool IsDottedDisc(List<ModelFace> patch)
    {
        var corners = patch.SelectMany(f => new[] { f.A, f.B, f.C }).ToList();
        var min = new Vector2(corners.Min(p => p.X), corners.Min(p => p.Z));
        var size = new Vector2(corners.Max(p => p.X), corners.Max(p => p.Z)) - min;
        if (size.X <= 0f || size.Y <= 0f)
        {
            return false;
        }

        var inside = new bool[Grid, Grid];
        var drawn = new bool[Grid, Grid];
        double light = 0;
        foreach (ModelFace face in patch)
        {
            Vector2 a = (new Vector2(face.A.X, face.A.Z) - min) / size * Grid;
            Vector2 b = (new Vector2(face.B.X, face.B.Z) - min) / size * Grid;
            Vector2 c = (new Vector2(face.C.X, face.C.Z) - min) / size * Grid;
            float area = ((b.X - a.X) * (c.Y - a.Y)) - ((c.X - a.X) * (b.Y - a.Y));
            if (MathF.Abs(area) < 1e-6f)
            {
                continue;
            }

            for (int y = 0; y < Grid; y++)
            {
                for (int x = 0; x < Grid; x++)
                {
                    float px = x + 0.5f, py = y + 0.5f;
                    float wb = (((px - a.X) * (c.Y - a.Y)) - ((c.X - a.X) * (py - a.Y))) / area;
                    float wc = (((b.X - a.X) * (py - a.Y)) - ((px - a.X) * (b.Y - a.Y))) / area;
                    if (inside[x, y] || wb < -1e-4f || wc < -1e-4f || wb + wc > 1.0001f)
                    {
                        continue;
                    }

                    inside[x, y] = true;
                    Rgba32 texel = face.Surface.Sample(face.UvA + (wb * (face.UvB - face.UvA)) + (wc * (face.UvC - face.UvA)));
                    if (texel.A / 255f >= face.Surface.Cutoff)
                    {
                        drawn[x, y] = true;
                        light += Vector3.Dot(new Vector3(texel.R, texel.G, texel.B) / 255f * face.Surface.Factor, new(0.2126f, 0.7152f, 0.0722f));
                    }
                }
            }
        }

        var dots = new List<Vector2>();
        int area2 = 0;
        for (int y = 0; y < Grid; y++)
        {
            for (int x = 0; x < Grid; x++)
            {
                area2 += inside[x, y] ? 1 : 0;
                if (drawn[x, y])
                {
                    dots.Add(new Vector2(x + 0.5f, y + 0.5f));
                }
            }
        }

        if (dots.Count == 0 || light / dots.Count > Dark)
        {
            return false;
        }

        var low = new Vector2(dots.Min(d => d.X), dots.Min(d => d.Y));
        var high = new Vector2(dots.Max(d => d.X), dots.Max(d => d.Y));
        Vector2 centre = (low + high) / 2f;
        Vector2 radius = Vector2.Max((high - low) / 2f + new Vector2(0.5f), Vector2.One);
        float round = dots.Count(d => ((d - centre) / radius).LengthSquared() <= 1.02f) / (float)dots.Count;
        float coverage = dots.Count / (float)area2;

        // Dots on every side of the middle: a disc under the thing, not a tuft beside it.
        int sides = dots.Select(d => (int)MathF.Floor((MathF.Atan2(d.Y - centre.Y, d.X - centre.X) + MathF.PI) / (MathF.PI / 4f)) % 8).Distinct().Count();
        return coverage is >= MinCoverage and <= MaxCoverage && round >= Round && sides == 8;
    }
}
