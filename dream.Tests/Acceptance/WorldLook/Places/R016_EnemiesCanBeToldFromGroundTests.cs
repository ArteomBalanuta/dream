using Dream.Rendering.Actors;
using Dream.Simulation.Content;
using Dream.Simulation.World.Geometry;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Places;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R016_EnemiesCanBeToldFromGroundTests
{
    private const string Id = "R016";

    [WorldLookFact(Id)]
    public void TheShippedPaintOfEveryEnemyUnderNoonLightStandsOutFromEveryGround()
    {
        CheckMeasure();
        NoonScene.Data data = Taken();
        List<(string, GeometryMaterialId, float, float)> seen = [];
        foreach (EnemyTemplate enemy in ContentCatalog.Shipped.Enemies)
        {
            EnemyVisual visual = EnemyVisualCatalog.Resolve(enemy.VisualKey);
            float body = Contrast.Figure(data.Lighting, Contrast.Paint(visual.ModelPath, visual.TintOffset), data.TowardCamera);
            seen.AddRange(NoonScene.Grounds.Select(g => (enemy.Key, g, body, Contrast.Ground(data.Lighting, g))));
        }

        Judge("computed light", seen);
    }

    [WorldLookFact(Id)]
    public void InThePictureAtNoonEveryEnemyStandsOutFromEveryGround()
    {
        CheckMeasure();
        NoonScene.Data data = Taken();
        Assert.True(data.FigureError == null, $"{Id}: the enemies could not be looked at: {data.FigureError}");
        int wanted = ContentCatalog.Shipped.Enemies.Count * NoonScene.Grounds.Length;
        Assert.True(data.Enemies.Count == wanted, $"{Id}: {data.Enemies.Count} of {wanted} enemy and ground pairs were seen");
        Judge("picture", data.Enemies.Select(e => (e.Who, e.Ground, e.Body, e.Beside)));
    }

    private static NoonScene.Data Taken()
    {
        NoonScene.Data data = NoonScene.Get();
        Assert.True(data.StageError == null, $"{Id}: the stage could not be used: {data.StageError}");
        return data;
    }

    private static void Judge(string what, IEnumerable<(string Who, GeometryMaterialId Ground, float Body, float Beside)> seen)
    {
        var all = seen.ToList();
        Assert.True(all.Count > 0, $"{Id}: no shipped enemy to compare");
        var weak = all.Where(s => !Contrast.Tells(s.Body, s.Beside)).ToList();
        string measured = string.Join(", ", weak.Select(s => FormattableString.Invariant(
            $"{s.Who} on {s.Ground}: {s.Body:0.000} against {s.Beside:0.000}, ratio {Contrast.Ratio(s.Body, s.Beside):0.00}")));
        Assert.True(weak.Count == 0,
            $"{Id}: looked for a contrast of at least {Contrast.Bar} between every enemy and every ground at noon ({what}); {weak.Count} of {all.Count} pairs are below: {measured}");
    }

    private static void CheckMeasure()
    {
        Assert.True(Contrast.Tells(0.15f, 0.3f), $"{Id}: the measure refuses a figure half as bright as its ground");
        Assert.False(Contrast.Tells(0.29f, 0.3f), $"{Id}: the measure accepts a figure as bright as its ground");
    }
}
