using Dream.Rendering.Ground;
using Dream.Rendering.Lighting;
using Dream.Rendering.Props;
using Dream.Simulation.World;
using Dream.Simulation.World.Geometry;
using OpenTK.Mathematics;

namespace Dream.Tests.Acceptance.WorldLook.Places;

// The scatter the game lays on a new world of the server, from the shipped ground manifests. No graphics context.
internal static class ScatterMap
{
    private static readonly Lazy<Data> Shared = new(() => Build(new Late("R055, R056")));

    internal sealed record Data(Map Ground, List<PropPlacement> Props, IReadOnlyList<GroundAsset> Assets, List<GroundPlacement> Placed);

    public static Data Get(string id)
    {
        try
        {
            return Shared.Value;
        }
        catch (Exception ex)
        {
            throw new Xunit.Sdk.XunitException($"{id}: the scatter of the shipped map could not be laid: {ex.Message}");
        }
    }

    // Whether a prop of the map covers this spot of the ground.
    public static bool Under(PropPlacement prop, Vector3 point)
    {
        PropFootprint footprint = (PropFootprint)new Late("R055, R056").Call(typeof(PropCatalog), "Footprint", prop.Kind)!;
        float yaw = MathHelper.DegreesToRadians(prop.YawDegrees);
        Vector3 d = point - prop.Position;
        float x = (d.X * MathF.Cos(yaw)) - (d.Z * MathF.Sin(yaw));
        float z = (d.X * MathF.Sin(yaw)) + (d.Z * MathF.Cos(yaw));
        return MathF.Abs(x) < footprint.HalfWidth * prop.Scale && MathF.Abs(z) < footprint.HalfDepth * prop.Scale;
    }

    private static Data Build(Late late)
    {
        int size = WorldDefaults.ServerNewWorldSize;
        Dream.Simulation.World.Map map = new(physics: null, generateStartupTerrain: true, width: size, depth: size);
        GeometryRenderExport export = map.CapturePresentationGeometryRenderExport(new Vector3(size / 2f, 2f, size / 2f), 400f);
        object lights = late.Make(typeof(PlacedLightIndex));
        late.Call(lights, "Collect", export, new Vector3(8.5f, 2.5f, 8.5f), new LightCollector());
        PropIndex props = (PropIndex)late.Make(typeof(PropIndex));
        late.Call(props, "Update", export, lights);
        object assets = late.Call(typeof(GroundAssetSet), "LoadShipped")!;
        List<GroundPlacement> placed = [];
        late.Call(typeof(GroundScatterLayout), "Build", props.Ground, props.Placements, assets, placed);
        return new Data(Map.Read(late, props.Ground), [.. props.Placements], ((GroundAssetSet)assets).Assets, placed);
    }
}
