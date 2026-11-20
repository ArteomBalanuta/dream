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
    ItemRarity Rarity,
    long ItemInstanceId = 0);

// What the ground items look like for one frame, GL-free so it can be tested: which are within reach of the camera,
// their model, a heading that never changes for an item, sorted by model so each model is one BeginRender.
// Reads the cache; keeps nothing, allocates nothing per frame once the destination list has grown.
public static class GroundDropLayout
{
    // By model (one BeginRender each), then by instance id: List.Sort is unstable, so without the id the order of
    // two drops of one model could change frame to frame.
    // A static Comparison: List.Sort(IComparer) wraps the comparer in a new delegate on every call.
    private static readonly Comparison<GroundDropInstance> ByModelThenId =
        static (a, b) =>
        {
            int byModel = ((int)a.Model).CompareTo((int)b.Model);
            return byModel != 0 ? byModel : a.ItemInstanceId.CompareTo(b.ItemInstanceId);
        };

    // A ring's lift above its drop's position, 0 to 3 mm in 0.5 mm steps by instance id: neighbouring rings that
    // overlap are never coplanar (no z-fight) and the ring still reads as flat. Adjacent ids always differ.
    public const int RingLiftSteps = 7;
    public const float RingLiftStep = 0.0005f;

    public static float RingLift(long itemInstanceId)
    {
        long step = itemInstanceId % RingLiftSteps;
        if (step < 0)
        {
            step += RingLiftSteps;
        }

        return step * RingLiftStep;
    }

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
                visual.Model, item.Position, YawDegrees(item.ItemInstanceId), visual.Scale, item.Rarity, item.ItemInstanceId));
        }

        if (destination.Count > 1)
        {
            destination.Sort(ByModelThenId);
        }
    }
}
