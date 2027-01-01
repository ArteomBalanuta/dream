using Dream.Rendering.Actors;
using OpenTK.Mathematics;

namespace Dream.Rendering.Look;

// The mean paint of what is seen of a dressed figure, which chooses its light by day (FigureLight). What the hands hold
// and the companion do not count.
public static class DressedPaint
{
    // The share of the figure each worn piece covers, measured in the picture from four facings, worn alone.
    private const float HeadShare = 0.19f;
    private const float BodyShare = 0.37f;
    private const float HandsShare = 0.25f;
    private const float LegsShare = 0.19f;
    private const float FeetShare = 0.23f;
    private const float BackShare = 0.20f;

    private static readonly Dictionary<string, Vector3> Pieces = PaintThePieces();

    public static Vector3 Of(Vector3 bodyPaint, in PlayerEquipmentVisuals equipment)
    {
        Vector3 sum = Vector3.Zero;
        float shares = 0f;
        Add(equipment.Head, HeadShare, ref sum, ref shares);
        Add(equipment.Body, BodyShare, ref sum, ref shares);
        Add(equipment.Hands, HandsShare, ref sum, ref shares);
        Add(equipment.Legs, LegsShare, ref sum, ref shares);
        Add(equipment.Feet, FeetShare, ref sum, ref shares);
        Add(equipment.Back, BackShare, ref sum, ref shares);

        // Shares that add up to more than the figure mean the pieces overlap and hide all of the body.
        return shares >= 1f ? sum / shares : sum + (bodyPaint * (1f - shares));
    }

    // The paint of the part of a body piece that lies on the chest.
    internal static Vector3 ChestPaintOf(string visualId) => throw new NotImplementedException();

    // A piece nothing is drawn for counts as an empty slot.
    private static void Add(string? visualId, float share, ref Vector3 sum, ref float shares)
    {
        if (visualId != null && Pieces.TryGetValue(visualId, out Vector3 paint))
        {
            sum += paint * share;
            shares += share;
        }
    }

    // The colour of each piece on screen: that of its parts, each by the surface of its box.
    private static Dictionary<string, Vector3> PaintThePieces()
    {
        Dictionary<string, Vector3> pieces = new(StringComparer.Ordinal);
        foreach (string visualId in ArmourMeshCatalog.KnownVisualIds)
        {
            EquipmentTint tint = EquipmentTintCatalog.Resolve(visualId);
            Vector3 sum = Vector3.Zero;
            float surface = 0f;
            foreach (ArmourPart part in ArmourMeshCatalog.Resolve(visualId)!.Parts)
            {
                Vector3 size = part.Size;
                float area = 2f * ((size.X * size.Y) + (size.Y * size.Z) + (size.Z * size.X));
                Vector4 colour = tint.Apply(
                    ArmourMeshCatalog.BaseColor(part.Material), EquipmentSurface.For(part.Material).AccentMix);
                sum += colour.Xyz * area;
                surface += area;
            }

            pieces.Add(visualId, sum / surface);
        }

        return pieces;
    }
}
