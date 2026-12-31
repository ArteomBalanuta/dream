using Dream.Rendering.Lighting;
using Dream.Tests.Integration;
using OpenTK.Mathematics;
using SharpGLTF.Schema2;
using Dream.Tests.Support;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Fire;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R031_FlamesSitOnTheirHolderTests
{
    // The author's reading of "sits on": the bowl ends no further under the resting point than a flame of the base is half
    // high (0.2 m), with a little room.
    private const float BowlGap = 0.25f;

    [WorldLookFact("R031")]
    public void A_Flame_Rests_On_Torch_Lantern_And_Brazier()
    {
        AssertSits("an example that sits", FireMeasures.Example(0f, Vector3.Zero));
        Assert.True(FireMeasures.Nearest(FireMeasures.Example(0f, Vector3.UnitY * 0.3f), s => FireMeasures.IsFlame(s)).All(f => f.Distance > FireMeasures.Reach),
            "R031: the measure refuses a flame 0.3 m above its resting point");

        FireRun run = FireRun.For("R031");
        AssertSits("the torch", run.Torch);
        // A lantern may show no flame of its own; one it shows has to sit.
        AssertNear("the lantern", FireMeasures.Nearest(run.Lantern, s => FireMeasures.IsFlame(s)));
        foreach (List<FireFrame> brazier in run.Braziers)
        {
            AssertSits("the brazier", brazier);
        }
    }

    // The resting point stands PlacedLightIndex.FlameHeight above the foot of the brazier that is drawn.
    [WorldLookFact("R031")]
    public void The_Shipped_Brazier_Reaches_Its_Flame()
    {
        Assert.True(Reaches(PlacedLightIndex.FlameHeight - 0.1f), "R031: the measure accepts a bowl just under the flame");
        Assert.False(Reaches(PlacedLightIndex.FlameHeight - 0.5f), "R031: the measure refuses a bowl half a metre under the flame");

        string path = Path.Combine(RepoRoot.Find(), "dream", "animations", "props", "brazier.glb");
        float top = ModelRoot.Load(path).LogicalNodes.Where(n => n.Mesh != null)
            .SelectMany(n => n.Mesh.Primitives.SelectMany(p => p.GetVertexAccessor("POSITION").AsVector3Array())
                .Select(v => System.Numerics.Vector3.Transform(v, n.WorldMatrix).Y))
            .DefaultIfEmpty(float.MinValue).Max();
        Assert.True(Reaches(top),
            $"R031: looked for a brazier whose top is at most {BowlGap} m under its flame at {PlacedLightIndex.FlameHeight} m, measured a top at {top:0.00} m");
    }

    // Up to the reach above the resting point, as a rim may stand in the foot of the flame.
    private static bool Reaches(float top) => PlacedLightIndex.FlameHeight - top is >= -FireMeasures.Reach and <= BowlGap;

    // A flame has to be there at midnight and, wherever it is drawn, to rest.
    private static void AssertSits(string holder, IReadOnlyList<FireFrame> frames)
    {
        List<(float Hour, float Distance)> found = FireMeasures.Nearest(frames, s => FireMeasures.IsFlame(s));
        Assert.True(found.Any(f => f.Hour == 0f), $"R031: looked for a flame at {holder} at midnight, found none");
        AssertNear(holder, found);
    }

    private static void AssertNear(string holder, List<(float Hour, float Distance)> found)
    {
        (float hour, float distance) = found.DefaultIfEmpty().MaxBy(f => f.Distance);
        Assert.True(distance <= FireMeasures.Reach,
            $"R031: looked for the flame within 0.1 m of the resting point of {holder}, measured {distance:0.000} m at {hour} h");
    }
}
