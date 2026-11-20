using Dream.Client.Replication;
using Dream.Rendering.Core;
using Dream.Rendering.Props;
using Dream.Simulation.Inventory;
using OpenTK.Mathematics;

namespace Dream.Rendering.Drops;

// One ground item ready to draw: its category model, where it lies, its fixed heading, scale and rarity.
public readonly record struct GroundDropInstance(
    GroundDropModel Model,
    Vector3 Position,
    float YawDegrees,
    float Scale,
    ItemRarity Rarity);

// What the ground items look like for one frame, GL-free so it can be tested: which are within reach of the camera,
// their model, a heading that never changes for an item, sorted by model so each model is one BeginRender.
// Reads the cache; keeps nothing, allocates nothing per frame once the destination list has grown.
public static class GroundDropLayout
{
    private static readonly IComparer<GroundDropInstance> ByModel = Comparer<GroundDropInstance>.Create(
        static (a, b) => ((int)a.Model).CompareTo((int)b.Model));

    // A fixed heading per item instance: an integer hash into [0, 360), so a drop never turns while it lies there.
    public static float YawDegrees(long itemInstanceId)
    {
        ulong x = unchecked((ulong)itemInstanceId);
        x ^= x >> 33;
        x = unchecked(x * 0xff51afd7ed558ccdUL);
        x ^= x >> 33;
        x = unchecked(x * 0xc4ceb9fe1a85ec53UL);
        x ^= x >> 33;
        return (float)(x % 360UL);
    }

    // The box a drop is culled and shadow-tested with: CullRadius round it, a hand below to CullHeight above.
    public static void Bounds(Vector3 p, out Vector3 min, out Vector3 max)
    {
        min = new Vector3(p.X - GroundDropCatalog.CullRadius, p.Y - 0.1f, p.Z - GroundDropCatalog.CullRadius);
        max = new Vector3(p.X + GroundDropCatalog.CullRadius, p.Y + GroundDropCatalog.CullHeight, p.Z + GroundDropCatalog.CullRadius);
    }

    public static void Collect(
        ClientGroundItemCache ground, Vector3 focus, in ViewFrustum frustum, List<GroundDropInstance> destination)
    {
        ArgumentNullException.ThrowIfNull(ground);
        ArgumentNullException.ThrowIfNull(destination);
        destination.Clear();
        float reach = PropRenderer.DrawDistance + GroundDropCatalog.CullRadius;
        float limit = reach * reach;
        for (int n = 0; n < ground.Count; n++)
        {
            ClientGroundItem item = ground[n];
            if (ClientGroundItemCache.HorizontalDistanceSquared(focus, item.Position) > limit)
            {
                continue;
            }

            Bounds(item.Position, out Vector3 min, out Vector3 max);
            if (!frustum.IntersectsAabb(min, max))
            {
                continue;
            }

            GroundDropVisual visual = GroundDropCatalog.Resolve(item.ItemKind);
            destination.Add(new GroundDropInstance(
                visual.Model, item.Position, YawDegrees(item.ItemInstanceId), visual.Scale, item.Rarity));
        }

        if (destination.Count > 1)
        {
            destination.Sort(ByModel);
        }
    }
}
