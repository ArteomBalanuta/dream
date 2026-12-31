using Dream.Rendering.Models;
using Dream.Simulation.World.Geometry;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Places;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R015_PlayerCanBeToldFromGroundTests
{
    private const string Id = "R015";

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
        Assert.True(data.Players.Count == NoonScene.Grounds.Length, $"{Id}: {data.Players.Count} of the 4 grounds were seen");
        Judge("picture", data.Players.Select(p => (p.Ground, p.Body, p.Beside)));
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
    }
}
