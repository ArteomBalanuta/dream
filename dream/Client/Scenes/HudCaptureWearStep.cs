using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Simulation.Content;
using Dream.Simulation.Inventory;

namespace Dream.Client.Scenes;

// The capture script's wear: step: "wear:<visual id>" shows that item alone on the local player, "wear:off"
// gives the own gear back. Pure, so the grammar is testable without a scene.
internal static class HudCaptureWearStep
{
    private const string StepPrefix = "wear:";

    // Any wear: text, so that a bad one reaches the step and is logged instead of being dropped.
    public static bool IsStep(string step) => step.StartsWith(StepPrefix, StringComparison.OrdinalIgnoreCase);

    // True: off, or the gear and light to show. False: why says what was refused.
    public static bool TryRead(
        string step, IEquipmentCatalog catalog, Func<string, HeldLightKind> lightOf,
        out bool off, out PlayerEquipmentVisuals gear, out HeldLightKind light, out string why)
    {
        off = false;
        gear = PlayerEquipmentVisuals.Empty;
        light = HeldLightKind.None;
        why = string.Empty;
        if (!IsStep(step))
        {
            why = $"{step} is not a wear step";
            return false;
        }

        string entry = step[StepPrefix.Length..].Trim();
        if (entry == "off")
        {
            off = true;
            return true;
        }

        if (entry.Length == 0)
        {
            why = "no item named";
            return false;
        }

        if (entry.StartsWith("set.", StringComparison.Ordinal) || entry.StartsWith("off.", StringComparison.Ordinal)
            || entry.Contains('+'))
        {
            why = $"{entry}: sets, several entries and off.<id> are not there yet";
            return false;
        }

        if (!catalog.TryGet(entry, out EquipmentItem? item))
        {
            why = $"unknown id {entry}";
            return false;
        }

        // The catalogue puts shields in the off hand, so the item's own slot is where it shows.
        string id = item.VisualId;
        switch (item.Slot)
        {
            case EquipmentSlot.MainHand: gear = new(MainHand: id); break;
            case EquipmentSlot.OffHand: gear = new(OffHand: id); break;
            case EquipmentSlot.Head: gear = new(Head: id); break;
            case EquipmentSlot.Body: gear = new(Body: id); break;
            case EquipmentSlot.Hands: gear = new(Hands: id); break;
            case EquipmentSlot.Feet: gear = new(Feet: id); break;
            case EquipmentSlot.Legs: gear = new(Legs: id); break;
            case EquipmentSlot.Back: gear = new(Back: id); break;
            case EquipmentSlot.Companion: gear = new(Companion: id); break;
            default:
                why = $"{id}: nothing is drawn in the {item.Slot} slot";
                return false;
        }

        light = lightOf(id);
        return true;
    }
}

internal static class HudCaptureActStep
{
    public static bool IsStep(string step) => throw new NotImplementedException();

    public static bool TryRead(string step, ContentCatalog content, out bool off, out PreviewMoment moment, out string why) =>
        throw new NotImplementedException();
}

internal static class HudCaptureCrowdStep
{
    public const int MaxPlayers = 8;

    public static bool IsStep(string step) => throw new NotImplementedException();

    public static bool TryRead(string step, out int players, out string why) => throw new NotImplementedException();
}
