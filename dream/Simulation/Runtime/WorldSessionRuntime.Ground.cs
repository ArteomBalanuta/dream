using Dream.Multiplayer.Protocol;
using Dream.Multiplayer.Sessions;
using Dream.Simulation.Enemies;
using Dream.Simulation.Inventory;
using Dream.Simulation.Persistence;
using OpenTK.Mathematics;

namespace Dream.Simulation.Runtime;

// Ground items (M3 workstream A): the session-facing side. The state and rules live in
// PlayerInventoryService.Ground.cs; this partial steps them on the tick, serves the pickup action and
// hands the host the changes to broadcast. Ground changes never travel as action results (a kill that
// drops an item runs inside the tick golden); the host sends them as ServerGroundItems.
public sealed partial class WorldSessionRuntime
{
    // Lapses claims and despawns old ground items; called once per tick from EnsureWolfExists (internal so a test can step
    // a long way at once).
    internal void StepGroundItems(ulong tick) => _inventory.StepGroundItems(tick);

    internal bool HasPendingGroundDeltas => _inventory.HasPendingGroundDeltas;

    // Moves the changes since the last drain into the lists (see PlayerInventoryService.DrainGroundDeltas).
    internal void DrainGroundDeltas(List<GroundItemSnapshot> upserts, List<long> removedIds)
        => _inventory.DrainGroundDeltas(upserts, removedIds);

    // Appends every ground item to destination, for a client's Reset.
    internal void CaptureGroundItems(List<GroundItemSnapshot> destination)
        => _inventory.CaptureGroundItems(destination);

    internal int GroundItemCount => _inventory.GroundItemCount;

    // Startup only: called by the persistence bridge's world restore, before the first tick and before any client
    // joins. Restored items queue no upsert (joiners get them in their Reset), so a mid-session restore would never
    // reach clients that already hold a ground list.
    internal void RestoreGroundItems(IReadOnlyList<PersistedItemInstance> items)
        => _inventory.RestoreGroundItems(items, CurrentServerTick);

    private AuthoritativeActionResult ProcessGroundPickupAction(
        PlayerActionMessage message,
        ConnectedPlayer player,
        GroundPickupIntent intent)
    {
        if (!TryResolveAuthoritativePlayerTarget(message.SessionId, out _, out IAuthoritativePlayerTarget? target)
            || target == null)
        {
            return CreateRejectedActionResult(message, "Ground pickup rejected because the player has no position.");
        }

        // Read before the pickup removes the item, for the "Looted" notice.
        bool known = _inventory.TryGetGroundItem(intent.ItemInstanceId, out string pickedKind, out ItemRarity pickedRarity);
        InventoryEquipOutcome outcome = RunInventoryAction(
            player,
            static (service, key, request) => service.TryPickUpGround(key, request.ItemInstanceId, request.Position, request.Tick),
            (intent.ItemInstanceId, Position: (Vector3)target.Position, Tick: CurrentServerTick));
        if (outcome == InventoryEquipOutcome.Equipped && known)
        {
            AddLootNotice(player.SessionId, new LootDrop(pickedKind, pickedRarity), lost: false, inventoryChanged: false);
        }

        return CompleteInventoryAction(message, player, outcome, "pickup");
    }

    private AuthoritativeActionResult ProcessInventoryDropAction(
        PlayerActionMessage message,
        ConnectedPlayer player,
        InventoryDropIntent intent)
    {
        if (!TryResolveAuthoritativePlayerTarget(message.SessionId, out _, out IAuthoritativePlayerTarget? target)
            || target == null)
        {
            return CreateRejectedActionResult(message, "Inventory drop rejected because the player has no position.");
        }

        // The position is the body centre: the item goes on the ground under the dropper's feet, snapped like
        // kill and /dev drops, so it never floats.
        Vector3 feet = (Vector3)target.Position - new Vector3(0f, EnemyActor.PlayerHalfHeight, 0f);
        InventoryEquipOutcome outcome = RunInventoryAction(
            player,
            static (service, key, request) => service.TryDropToGround(
                key,
                request.Intent.SlotIndex,
                request.Intent.ItemInstanceId,
                request.Position,
                request.ActorId,
                request.Tick),
            (Intent: intent, Position: SnapDrop(feet, feet.X, feet.Z), target.ActorId, Tick: CurrentServerTick));
        return CompleteInventoryAction(message, player, outcome, "drop");
    }
}
