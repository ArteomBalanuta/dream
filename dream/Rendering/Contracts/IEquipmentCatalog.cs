using System.Diagnostics.CodeAnalysis;
using Dream.Rendering.Actors;
using Dream.Simulation.Inventory;
using OpenTK.Mathematics;

namespace Dream.Rendering.Contracts;

public enum HeldGrip { None, Hand, Shield, Hanging }

public enum EquipmentForm
{
    Model,      // a GLB in animations/equipment
    Parts,      // today's part model of this id
    Generic,    // the plain form of the slot or hand, for an id without either
}

// One item as the game sees it. Immutable; one object per id for the life of the process.
public sealed class EquipmentItem
{
    public required int Index { get; init; }                 // 0..Count-1, for arrays kept per item
    public required string VisualId { get; init; }
    public required EquipmentSlot Slot { get; init; }
    public required EquipmentForm Form { get; init; }
    public string? ModelPath { get; init; }                  // set only when Form is Model
    public required string PartsId { get; init; }            // the id whose part model stands in for this item
    public string? SetId { get; init; }
    public required EquipmentTier Tier { get; init; }
    public required EquipmentTint Tint { get; init; }
    public int Draws { get; init; }
    public Vector3 Min { get; init; }                        // bounds in the item's rest frame
    public Vector3 Max { get; init; }
    public ReadOnlyMemory<string> HiddenRegions { get; init; }   // empty unless Form is Model
    public HeldGrip Grip { get; init; }
    public string? Socket { get; init; }                     // "grip" or "shield" for held items; null for worn ones, which need none
    public string? Kind { get; init; }                       // a row of ActionTable; null: no manifest says it, motion then asks the table by id
    public bool IsRanged { get; init; }
    public float LengthMetres { get; init; }
    public Vector3? FlamePoint { get; init; }                // in the frame of the form that is drawn
    public Vector3? SecondHand { get; init; }
    public Vector3 PartsOffset { get; init; }                // added to the part model in the item's frame; zero but for the stand-in of a Hanging model
}

public sealed record EquipmentSet(string Id, string Title, ReadOnlyMemory<EquipmentItem> Items);

// Every member may be called from any thread at any time after the catalogue is made, and none allocates.
public interface IEquipmentCatalog
{
    IReadOnlyList<EquipmentItem> Items { get; }              // sorted by VisualId, ordinal
    IReadOnlyList<EquipmentSet> Sets { get; }                // leather, iron, plate, sorcerer

    // The items of the slot, sorted; MainHand gives held items that are not shields, OffHand the shields.
    // Empty for Neck and the rings.
    ReadOnlySpan<EquipmentItem> InSlot(EquipmentSlot slot);

    // The item of a known id; false for null, empty or unknown. Never throws, logs nothing.
    bool TryGet(string? visualId, [NotNullWhen(true)] out EquipmentItem? item);

    // The item, or the generic form of the slot for an unknown id. Never null. ArgumentOutOfRangeException
    // for a slot nothing is drawn in (Neck, the rings).
    EquipmentItem Resolve(EquipmentSlot slot, string visualId);

    // The same id as Parts or Generic: other flame point and bounds, no hidden region. Grip and Kind stay
    // those of the item, so the hand does not change while a model loads. For a Hanging item PartsOffset
    // moves the old lantern down until the top of its bail is at the origin, and FlamePoint includes that.
    // An item without a model is returned as it is.
    EquipmentItem WithoutModel(EquipmentItem item);
}
