using System.Diagnostics.CodeAnalysis;
using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Simulation.Inventory;

namespace Dream.Rendering.Equipment;

// An empty catalogue: no manifest or part list is read yet, so no id is known and every drawn slot
// resolves to its plain form.
public sealed class EquipmentCatalog : IEquipmentCatalog
{
    private static readonly Lazy<IEquipmentCatalog> ShippedCatalog = new(() => new EquipmentCatalog());

    // Indexed by slot; null where nothing is drawn.
    private readonly EquipmentItem?[] _generic = new EquipmentItem?[EquipmentSlots.Count];

    private EquipmentCatalog()
    {
        EquipmentItem held = Generic(0, EquipmentSlot.MainHand, "held.generic", HeldGrip.Hand, "grip");
        _generic[(int)EquipmentSlot.MainHand] = held;
        _generic[(int)EquipmentSlot.OffHand] = held;
        Worn(1, EquipmentSlot.Head, "worn.head.leather-cap");
        Worn(2, EquipmentSlot.Body, "worn.body.leather-vest");
        Worn(3, EquipmentSlot.Hands, "worn.hands.leather-gloves");
        Worn(4, EquipmentSlot.Legs, "worn.legs.leather-leggings");
        Worn(5, EquipmentSlot.Feet, "worn.feet.leather-boots");
        Worn(6, EquipmentSlot.Back, "worn.back.travel-cloak");
        Worn(7, EquipmentSlot.Companion, "worn.companion.ember-wisp");
    }

    public static IEquipmentCatalog Shipped => ShippedCatalog.Value;

    // Neither the folder nor the log is used until manifests are read.
    public static IEquipmentCatalog Load(string folder, Action<string> log) => new EquipmentCatalog();

    public IReadOnlyList<EquipmentItem> Items => [];

    public IReadOnlyList<EquipmentSet> Sets => [];

    public ReadOnlySpan<EquipmentItem> InSlot(EquipmentSlot slot) => [];

    public bool TryGet(string? visualId, [NotNullWhen(true)] out EquipmentItem? item)
    {
        item = null;
        return false;
    }

    public EquipmentItem Resolve(EquipmentSlot slot, string visualId) =>
        ((int)slot < _generic.Length ? _generic[(int)slot] : null)
        ?? throw new ArgumentOutOfRangeException(nameof(slot), slot, "Nothing is drawn in this slot.");

    public EquipmentItem WithoutModel(EquipmentItem item) => item;

    private void Worn(int index, EquipmentSlot slot, string partsId) =>
        _generic[(int)slot] = Generic(index, slot, partsId, HeldGrip.None, socket: null);

    private static EquipmentItem Generic(int index, EquipmentSlot slot, string partsId, HeldGrip grip, string? socket) => new()
    {
        Index = index,
        VisualId = partsId,
        Slot = slot,
        Form = EquipmentForm.Generic,
        PartsId = partsId,
        Tier = EquipmentTier.Common,
        Tint = EquipmentTint.Neutral,
        Grip = grip,
        Socket = socket,
    };
}
