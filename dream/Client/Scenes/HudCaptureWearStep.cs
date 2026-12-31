using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Simulation.Inventory;

namespace Dream.Client.Scenes;

// The capture script's wear: step. Pure, so the grammar is testable without a scene.
internal static class HudCaptureWearStep
{
    public static bool TryRead(
        string step, IEquipmentCatalog catalog, Func<string, HeldLightKind> lightOf,
        out bool off, out PlayerEquipmentVisuals gear, out HeldLightKind light, out string why) =>
        throw new NotImplementedException();
}
