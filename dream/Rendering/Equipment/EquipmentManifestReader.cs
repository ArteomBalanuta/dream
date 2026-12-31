using System.Diagnostics.CodeAnalysis;
using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Simulation.Inventory;
using OpenTK.Mathematics;

namespace Dream.Rendering.Equipment;

internal sealed record HeldManifest(
    HeldGrip Grip, string Kind, bool Ranged, float LengthMetres, string Socket, Vector3? SecondHand, Vector3? Flame);

internal sealed record EquipmentManifest(
    string Id, EquipmentSlot Slot, string? SetId, EquipmentTier Tier, int Draws, Vector3 Min, Vector3 Max, string[] Hides,
    HeldManifest? Held);

internal static class EquipmentManifestReader
{
    internal static bool TryRead(string path, [NotNullWhen(true)] out EquipmentManifest? manifest, out string why) =>
        throw new NotImplementedException();
}
