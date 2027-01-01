using Dream.Rendering.Models;
using Dream.Simulation.World.Geometry;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Places;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R015_PlayerCanBeToldFromGroundTests
{
    private const string Id = "R015";

    // Pairs of armour and ground that miss the bar and that no light mends, each with the ratio it may not fall below:
    // the measured one less the spread between runs. The list can only get shorter.
    // The three iron pairs pass with the light off (1.32 on dirt, 1.21 on sand, 1.40 on stone, single pictures). The
    // light stays because iron needs it on grass, the most common ground, with and without a torch, and no single
    // light frees iron on all four. Sorcerer on grass and plate on stone miss with the light off as well.
    private static readonly (string Who, GeometryMaterialId Ground, float Floor)[] KnownPairs =
    [
        ("player in sorcerer", GeometryMaterialId.Grass, 1.09f),
        ("player in plate", GeometryMaterialId.Stone, 1.14f),
        ("player in iron", GeometryMaterialId.Dirt, 1.09f),
        ("player in iron", GeometryMaterialId.Sand, 1.05f),
        ("player in iron", GeometryMaterialId.Stone, 1.05f),
    ];

    [WorldLookFact(Id)]
    public void TheShippedPaintUnderNoonLightStandsOutFromEveryGround()
    {
        CheckMeasure();
        NoonScene.Data data = Taken();
        Vector3 paint = Contrast.Paint(PlayerModelAssetDefinition.ModelPath, Vector3.Zero);
        float player = Contrast.Figure(data.Lighting, paint, data.TowardCamera);
        Judge("computed light", NoonScene.Grounds.Select(g => (g, player, Contrast.Ground(data.Lighting, g))));
    }

    [WorldLookFact(Id)]
    public void InThePictureAtNoonTheBodyStandsOutFromEveryGround()
    {
        CheckMeasure();
        NoonScene.Data data = Taken();
        Assert.True(data.FigureError == null, $"{Id}: the player could not be looked at: {data.FigureError}");
        int expected = NoonScene.Grounds.Length * (1 + NoonScene.Armour.Length);
        Assert.True(data.Players.Count == expected, $"{Id}: {data.Players.Count} of the {expected} readings were taken");
        string measured = string.Join(", ", data.Players.Select(Describe));
        Console.WriteLine($"{Id}: {measured}");

        List<string> faults = Faults(data.Players);
        faults.AddRange(KnownPairs
            .Where(k => !data.Players.Any(p => p.Who == k.Who && p.Ground == k.Ground))
            .Select(k => $"{k.Who} on {k.Ground} is named but was not seen"));
        Assert.True(faults.Count == 0,
            $"{Id}: at noon (picture): {string.Join("; ", faults)}. Measured {measured}");
    }

    private static string Describe(NoonScene.Seen s) => FormattableString.Invariant(
        $"{s.Who} on {s.Ground}: {s.Body:0.000} ground {s.Beside:0.000} ratio {Contrast.Ratio(s.Body, s.Beside):0.000}");

    // What is wrong with these readings: a pair that misses the bar, or a named one below its floor or no longer open.
    private static List<string> Faults(IEnumerable<NoonScene.Seen> seen)
    {
        List<string> faults = [];
        foreach (NoonScene.Seen s in seen)
        {
            float ratio = Contrast.Ratio(s.Body, s.Beside);
            float? floor = KnownPairs.Where(k => k.Who == s.Who && k.Ground == s.Ground).Select(k => (float?)k.Floor).FirstOrDefault();
            if (floor == null)
            {
                if (ratio < Contrast.Bar)
                {
                    faults.Add(FormattableString.Invariant($"{s.Who} on {s.Ground} misses {Contrast.Bar} with {ratio:0.000}"));
                }
            }
            else if (ratio >= Contrast.Bar)
            {
                faults.Add(FormattableString.Invariant($"{s.Who} on {s.Ground} passes with {ratio:0.000}: take it off the list"));
            }
            else if (ratio < floor)
            {
                faults.Add(FormattableString.Invariant($"{s.Who} on {s.Ground} fell to {ratio:0.000}, below its floor {floor}"));
            }
        }

        return faults;
    }

    private static NoonScene.Data Taken()
    {
        NoonScene.Data data = NoonScene.Get();
        Assert.True(data.StageError == null, $"{Id}: the stage could not be used: {data.StageError}");
        return data;
    }

    private static void Judge(string what, IEnumerable<(GeometryMaterialId Ground, float Body, float Beside)> seen)
    {
        var all = seen.ToList();
        Assert.True(all.Count > 0, $"{Id}: nothing to compare");
        string measured = string.Join(", ", all.Select(s => FormattableString.Invariant(
            $"{s.Ground}: player {s.Body:0.000} ground {s.Beside:0.000} ratio {Contrast.Ratio(s.Body, s.Beside):0.00}")));
        Assert.True(all.TrueForAll(s => Contrast.Tells(s.Body, s.Beside)),
            $"{Id}: looked for a contrast of at least {Contrast.Bar} between the player and every ground at noon ({what}); measured {measured}");
    }

    // The measure tells a light figure on dark ground and refuses one as bright as its ground.
    private static void CheckMeasure()
    {
        Assert.True(Contrast.Tells(0.45f, 0.3f), $"{Id}: the measure refuses a figure half as bright again as its ground");
        Assert.False(Contrast.Tells(0.31f, 0.3f), $"{Id}: the measure accepts a figure as bright as its ground");

        static List<string> Made(string who, GeometryMaterialId ground, float ratio) =>
            Faults([new NoonScene.Seen(who, ground, ratio, 1f)]);
        Assert.True(Made("player in leather", GeometryMaterialId.Grass, 1.19f).Count == 1, $"{Id}: an unnamed pair at 1.19 passes");
        Assert.True(Made("player in iron", GeometryMaterialId.Dirt, 1.08f).Count == 1, $"{Id}: a named pair below its floor passes");
        Assert.True(Made("player in iron", GeometryMaterialId.Dirt, 1.09f).Count == 0, $"{Id}: a named pair at its floor is refused");
        Assert.True(
            Made("player in iron", GeometryMaterialId.Dirt, Contrast.Bar) is [var open] && open.Contains("take it off the list", StringComparison.Ordinal),
            $"{Id}: a named pair that passes stays on the list");
    }
}
