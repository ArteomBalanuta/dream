using System.Numerics;
using Dream.Assets;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Places;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R035_CornersAreSoftlyDarkerTests
{
    private const string Id = "R035";

    [WorldLookFact(Id)]
    public void TheGroundAtTheFootOfAWallIsSoftlyDarker()
    {
        // One value per NoonScene.WallDistances: a shade that fades out, then an even floor and a hard stripe.
        Assert.True(SoftlyDarker([0.7f, 0.76f, 0.84f, 0.91f, 0.96f, 0.99f]), $"{Id}: the measure refuses a soft shade");
        Assert.False(SoftlyDarker([1f, 1f, 1f, 1f, 1f, 1f]), $"{Id}: the measure accepts ground without shade");
        Assert.False(SoftlyDarker([0.7f, 0.7f, 1f, 1f, 1f, 1f]), $"{Id}: the measure accepts a hard stripe");

        NoonScene.Data data = NoonScene.Get();
        Assert.True(data.StageError == null, $"{Id}: the stage could not be used: {data.StageError}");
        Assert.True(data.WallError == null, $"{Id}: no wall could be looked at: {data.WallError}");
        NoonScene.WallProfile walls = data.Walls!;
        static string Measured(float[] shares) => string.Join(", ", shares.Select((s, i) => FormattableString.Invariant(
            $"{NoonScene.WallDistances[i]:0.00} m {s:0.000}")));

        // Either picture will do: the plain tiles hold no paint to hide a shade, but a shade may be part of the
        // shipped ground shading only.
        Assert.True(SoftlyDarker(walls.Plain) || SoftlyDarker(walls.Drawn),
            $"{Id}: looked for ground that darkens softly towards the foot of a wall at noon; measured brightness by distance as a share of the ground 1 m further out ({walls.Metres} m of wall): plain tiles {Measured(walls.Plain)}; as shipped {Measured(walls.Drawn)}");
    }

    [WorldLookFact(Id)]
    public void TheInnerCornersOfTheHousesAreSoftlyDarker()
    {
        Assert.True(InnerCorners.SoftlyDarker(InnerCorners.Measure(Corner(d => 0.4f + MathF.Min(d, 0.3f)))),
            $"{Id}: the measure refuses a wall painted darker towards its inner corner");
        Assert.False(InnerCorners.SoftlyDarker(InnerCorners.Measure(Corner(_ => 0.7f))),
            $"{Id}: the measure accepts an evenly painted corner");

        List<string> wanting = [];
        foreach (string house in new[] { "cottage", "hovel", "inn" })
        {
            InnerCorners.Result r = InnerCorners.Measure(ModelFile.Load(AssetPaths.Animation(Path.Combine("props", house + ".glb"))));
            if (!InnerCorners.SoftlyDarker(r))
            {
                wanting.Add(FormattableString.Invariant(
                    $"{house}: {r.Faces} faces with an inner corner, darker by {r.CloseDarkening:P1} within 8 cm and {r.HalfDarkening:P1} within 20 cm"));
            }
        }

        Assert.True(wanting.Count == 0,
            $"{Id}: looked for wall paint at least 5 % darker at the inner corners of every house, fading out; measured {string.Join("; ", wanting)}");
    }

    // The ground from the wall outwards, each as a share of the ground a metre further out. "Softly darker" is the
    // requirement's word; the numbers are the author's own lenient reading: at least 4 % darker at the foot, no single
    // step of more than 70 % of that (the last one to 1 included), and never darker further out by more than 6 %,
    // which is the grain that was left when this was written (5 %) and a little over.
    private static bool SoftlyDarker(float[] shares)
    {
        float[] darkening = [.. shares.Select(s => 1f - s), 0f];
        float foot = darkening[0];
        return foot >= 0.04f
            && darkening.Zip(darkening.Skip(1)).All(p => p.Second <= p.First + 0.06f && p.First - p.Second <= 0.7f * foot);
    }

    // Two walls that meet: one along x at z = 0, facing +z, and one along z at x = 0, facing +x.
    private static List<ModelFile.Triangle> Corner(Func<float, float> paint)
    {
        ModelFile.Triangle Face(Vector3 a, Vector3 b, Vector3 c, Func<Vector3, float> fromCorner)
        {
            ModelFile.Triangle bare = new(a, b, c, (_, _) => Vector3.One);
            return bare with { Colour = (u, v) => new Vector3(paint(fromCorner(bare.At(u, v)))) };
        }

        List<ModelFile.Triangle> walls = [];
        for (float s = 0f; s < 0.99f; s += 0.1f)
        {
            walls.Add(Face(new(s, 0f, 0f), new(s + 0.1f, 0f, 0f), new(s, 1f, 0f), p => p.X));
            walls.Add(Face(new(s + 0.1f, 0f, 0f), new(s + 0.1f, 1f, 0f), new(s, 1f, 0f), p => p.X));
            walls.Add(Face(new(0f, 0f, s + 0.1f), new(0f, 0f, s), new(0f, 1f, s), p => p.Z));
            walls.Add(Face(new(0f, 0f, s + 0.1f), new(0f, 1f, s), new(0f, 1f, s + 0.1f), p => p.Z));
        }

        return walls;
    }
}
