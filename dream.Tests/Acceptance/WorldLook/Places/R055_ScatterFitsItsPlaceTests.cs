using Dream.Rendering.Ground;
using Dream.Rendering.Props;
using Dream.Simulation.World.Geometry;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Places;

public sealed class R055_ScatterFitsItsPlaceTests
{
    private const string Id = "R055";

    [WorldLookFact(Id)]
    public void NothingLiesInAWallOnARoadFloatingOrOnGroundThatDoesNotSuitIt()
    {
        CheckMeasure();
        ScatterMap.Data data = ScatterMap.Get(Id);
        Assert.True(data.Placed.Count > 0, $"{Id}: no scatter was laid on the shipped map");
        PropPlacement[] houses = [.. data.Props.Where(p => p.Kind is PropKind.Cottage or PropKind.Inn or PropKind.Hovel)];
        Dictionary<string, List<string>> faults = [];
        foreach (GroundPlacement p in data.Placed)
        {
            GroundAsset asset = data.Assets[p.Asset];
            bool decal = GroundAssetSet.IsDecalClass(asset.Class);
            string? fault = Fault(data.Ground, p.Position, (decal ? asset.Radius : asset.Footprint) * p.Scale, asset.Class)
                ?? (houses.Any(h => ScatterMap.Under(h, p.Position)) ? "inside a house" : null);
            if (fault != null)
            {
                if (!faults.TryGetValue(fault, out List<string>? list))
                {
                    faults[fault] = list = [];
                }

                list.Add(FormattableString.Invariant($"{asset.Id} at {p.Position.X:0.0},{p.Position.Z:0.0}"));
            }
        }

        string measured = string.Join("; ", faults.Select(f => $"{f.Value.Count} {f.Key}, such as {string.Join(" and ", f.Value.Take(2))}"));
        Assert.True(faults.Count == 0,
            $"{Id}: looked for every piece of scatter on level ground of a fitting kind, off the roads and outside walls; measured of {data.Placed.Count} pieces: {measured}");
    }

    // The ground under a piece is the disc it stands on (the manifest's footprint; a decal's radius). A column 25 cm
    // or more above it is a wall, one as far below leaves it in the air: the author's own lenient reading, as the
    // terrain's steps are a whole metre. Which kinds lie where is the author's own lenient reading too: flowers
    // need soil or sand (wiry grass, a bush or a pine may cling to rock), and only flat stains may lie on a trail.
    private static string? Fault(Map ground, Vector3 at, float radius, GroundAssetClass kind)
    {
        if (ground.At((int)MathF.Floor(at.X), (int)MathF.Floor(at.Z)) is not { } under)
        {
            return "over nothing";
        }

        bool decal = GroundAssetSet.IsDecalClass(kind);
        if (!decal && under.Material == GeometryMaterialId.GrassPath)
        {
            return "on a road";
        }

        if (kind is GroundAssetClass.Flower
            && under.Material is GeometryMaterialId.Stone or GeometryMaterialId.Rock or GeometryMaterialId.Snow)
        {
            return "flowers on stone or snow";
        }

        for (int i = 0; i < 9; i++)
        {
            float x = at.X + (i == 8 ? 0f : radius * MathF.Cos(i * MathF.PI / 4f));
            float z = at.Z + (i == 8 ? 0f : radius * MathF.Sin(i * MathF.PI / 4f));
            float? top = ground.At((int)MathF.Floor(x), (int)MathF.Floor(z)) is { } column ? column.TopY + 1f : null;
            if (top > at.Y + 0.25f)
            {
                return "in a wall";
            }

            if (top == null || top < at.Y - 0.25f)
            {
                return "floating";
            }
        }

        return null;
    }

    // A flat lawn takes a tuft; a step up beside it, a drop and a trail do not, and stone takes no flower.
    private static void CheckMeasure()
    {
        Map Lawn(int neighbourTop, GeometryMaterialId material)
        {
            StaticGround.Column?[,] columns = new StaticGround.Column?[4, 4];
            for (int x = 0; x < 4; x++)
            {
                for (int z = 0; z < 4; z++)
                {
                    columns[x, z] = new StaticGround.Column(x == 2 ? neighbourTop : 0, material, false);
                }
            }

            return new Map(columns);
        }

        Vector3 at = new(1.9f, 1f, 1.5f);
        Assert.True(Fault(Lawn(0, GeometryMaterialId.Grass), at, 0.25f, GroundAssetClass.Grass) == null, $"{Id}: the measure refuses a tuft on a flat lawn");
        Assert.True(Fault(Lawn(1, GeometryMaterialId.Grass), at, 0.25f, GroundAssetClass.Grass) != null, $"{Id}: the measure accepts a tuft in a wall");
        Assert.True(Fault(Lawn(-1, GeometryMaterialId.Grass), at, 0.25f, GroundAssetClass.Grass) != null, $"{Id}: the measure accepts a tuft over a drop");
        Assert.True(Fault(Lawn(0, GeometryMaterialId.GrassPath), at, 0.25f, GroundAssetClass.Grass) != null, $"{Id}: the measure accepts a tuft on a road");
        Assert.True(Fault(Lawn(0, GeometryMaterialId.Stone), at, 0.25f, GroundAssetClass.Flower) != null, $"{Id}: the measure accepts a flower on stone");
    }
}
