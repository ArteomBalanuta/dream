using Dream.Rendering.Actors;
using OpenTK.Mathematics;

namespace Dream.Rendering.Look;

// The paint that chooses the light of a dressed figure by day (FigureLight). The chest is what stands against the ground:
// a dark one gets no light, whatever else is worn, and neither does one under a cloak. Otherwise it is the mean paint of
// what is seen of the figure, held within two bounds. What the hands hold and the companion do not count.
public static class DressedPaint
{
    // The share of the figure each worn piece covers, measured in the picture from four facings, worn alone.
    private const float HeadShare = 0.19f;
    private const float BodyShare = 0.37f;
    private const float HandsShare = 0.25f;
    private const float LegsShare = 0.19f;
    private const float FeetShare = 0.23f;
    private const float BackShare = 0.20f;

    // A mean below the limit of the light counts as one on it, so that the light never jumps to none; the margin keeps
    // rounding from ending below the limit.
    private const float LeastBrightness = FigureLight.DarkerThanEveryGround * 1.0001f;

    // With a chest piece the mean counts as no brighter than this, which is about that of full plate.
    private const float MostBrightnessWithChestPiece = 0.247f;

    // Where the chest lies, in the frame of the torso.
    private const float ChestHalfWidth = 0.2f;
    private const float ChestBottom = 0.4f;
    private const float ChestTop = 0.7f;

    private static readonly Dictionary<string, Vector3> Pieces = PaintThePieces(static _ => true);

    // The paint of each body piece on the chest alone.
    private static readonly Dictionary<string, Vector3> Chests = PaintThePieces(IsOnTheChest);

    public static Vector3 Of(Vector3 bodyPaint, in PlayerEquipmentVisuals equipment)
    {
        Vector3 chest = default;
        bool hasChestPiece = equipment.Body != null && Chests.TryGetValue(equipment.Body, out chest);
        if (hasChestPiece)
        {
            if (FigureLight.NoonBrightness(chest) < FigureLight.DarkerThanEveryGround)
            {
                return chest;
            }

            if (equipment.Back != null && Pieces.ContainsKey(equipment.Back))
            {
                // Black paint gets no light.
                return Vector3.Zero;
            }
        }

        Vector3 sum = Vector3.Zero;
        float shares = 0f;
        Add(equipment.Head, HeadShare, ref sum, ref shares);
        Add(equipment.Body, BodyShare, ref sum, ref shares);
        Add(equipment.Hands, HandsShare, ref sum, ref shares);
        Add(equipment.Legs, LegsShare, ref sum, ref shares);
        Add(equipment.Feet, FeetShare, ref sum, ref shares);
        Add(equipment.Back, BackShare, ref sum, ref shares);

        // Shares that add up to more than the figure mean the pieces overlap and hide all of the body. The body still
        // takes part with no weight, so that a paint of it that is not finite stays so.
        Vector3 mean = (sum + (bodyPaint * MathF.Max(1f - shares, 0f))) / MathF.Max(shares, 1f);

        // The brightness grows in proportion to the paint, so one factor brings it to a bound.
        float brightness = FigureLight.NoonBrightness(mean);
        if (brightness < LeastBrightness)
        {
            return mean * (LeastBrightness / brightness);
        }

        return hasChestPiece && brightness > MostBrightnessWithChestPiece
            ? mean * (MostBrightnessWithChestPiece / brightness)
            : mean;
    }

    // The paint of the part of a body piece that lies on the chest.
    internal static Vector3 ChestPaintOf(string visualId) => Chests[visualId];

    // A piece nothing is drawn for counts as an empty slot.
    private static void Add(string? visualId, float share, ref Vector3 sum, ref float shares)
    {
        if (visualId != null && Pieces.TryGetValue(visualId, out Vector3 paint))
        {
            sum += paint * share;
            shares += share;
        }
    }

    // The box of the part, taken unturned, reaches into the height of the chest and its middle lies between the arms.
    private static bool IsOnTheChest(ArmourPart part) =>
        MathF.Abs(part.Center.X) <= ChestHalfWidth
        && part.Center.Y + (part.Size.Y / 2f) >= ChestBottom
        && part.Center.Y - (part.Size.Y / 2f) <= ChestTop;

    // The colour of each piece on screen: that of its parts that count, or of all of them when none does, each by the
    // surface of its box.
    private static Dictionary<string, Vector3> PaintThePieces(Func<ArmourPart, bool> counts)
    {
        Dictionary<string, Vector3> pieces = new(StringComparer.Ordinal);
        foreach (string visualId in ArmourMeshCatalog.KnownVisualIds)
        {
            EquipmentTint tint = EquipmentTintCatalog.Resolve(visualId);
            Vector3 sum = Vector3.Zero;
            float surface = 0f;
            IReadOnlyList<ArmourPart> parts = ArmourMeshCatalog.Resolve(visualId)!.Parts;
            ArmourPart[] counted = [.. parts.Where(counts)];
            foreach (ArmourPart part in counted.Length > 0 ? counted : parts)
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
