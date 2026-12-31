using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Simulation.Inventory;

namespace Dream.Rendering.Equipment;

// The plain form of each drawn slot, for an id the game has nothing for. Both hands share the held one.
internal static class GenericEquipment
{
    // The worn ones have ids of their own, outside the pattern of a manifest: their part model is that of another item.
    internal static readonly (EquipmentSlot Slot, string Id, string PartsId)[] Forms =
    [
        (EquipmentSlot.MainHand, WeaponMeshCatalog.GenericVisualId, WeaponMeshCatalog.GenericVisualId),
        (EquipmentSlot.Head, "generic.head", "worn.head.leather-cap"),
        (EquipmentSlot.Body, "generic.body", "worn.body.leather-vest"),
        (EquipmentSlot.Hands, "generic.hands", "worn.hands.leather-gloves"),
        (EquipmentSlot.Legs, "generic.legs", "worn.legs.leather-leggings"),
        (EquipmentSlot.Feet, "generic.feet", "worn.feet.leather-boots"),
        (EquipmentSlot.Back, "generic.back", "worn.back.travel-cloak"),
        (EquipmentSlot.Companion, "generic.companion", "worn.companion.ember-wisp"),
    ];

    internal static string PartsIdOf(EquipmentSlot slot)
    {
        EquipmentSlot drawn = slot == EquipmentSlot.OffHand ? EquipmentSlot.MainHand : slot;
        return Array.Find(Forms, form => form.Slot == drawn).PartsId;
    }

    internal static EquipmentItem Item(int index, EquipmentSlot slot, string id, string partsId)
    {
        bool held = slot == EquipmentSlot.MainHand;
        (var min, var max) = PartEquipment.Bounds(partsId);
        return new EquipmentItem
        {
            Index = index,
            VisualId = id,
            Slot = slot,
            Form = EquipmentForm.Generic,
            PartsId = partsId,
            Tier = EquipmentTier.Common,
            Tint = EquipmentTint.Neutral,
            Draws = 1,
            Min = min,
            Max = max,
            Grip = held ? HeldGrip.Hand : HeldGrip.None,
            Socket = held ? "grip" : null,
            LengthMetres = held ? HeldItemScale.TargetLengthMetres(partsId) : 0f,
        };
    }
}
