using Dream.Multiplayer.Diagnostics;
using Dream.Multiplayer.Protocol;
using Dream.Multiplayer.Sessions;
using Dream.Simulation.Content;
using Dream.Simulation.Determinism;
using Dream.Simulation.Inventory;
using OpenTK.Mathematics;

namespace Dream.Simulation.Runtime;

// A kill's loot reaching the killer (wave I). Loot is rolled on the tick, where the enemy dies, from
// counter seeds only. The notices it produces travel as InventoryPushMessage through the host's
// pending-connection-reply route, never as an action result: kills happen inside the tick golden, which
// hashes every result.
internal readonly record struct SessionInventoryPush(PlayerSessionId SessionId, InventoryPushMessage Message);

public sealed partial class WorldSessionRuntime
{
    // What one session has gained or lost since the host last drained the pushes.
    private sealed class PendingLoot
    {
        public readonly List<LootNotice> Notices = new(InventoryPushMessage.MaxNotices);
        public bool InventoryChanged;
    }

    // At most one entry per session, removed on detach and when the registry forgets the session, and
    // at most MaxNotices notices each, so a host that never drains cannot grow it.
    private readonly Dictionary<PlayerSessionId, PendingLoot> _pendingLoot = new();

    // Content the loot reads its enemy templates and tables from; the shipped catalog unless a test
    // sets another. Granted item kinds always come from the shipped catalog (PlayerInventoryService).
    internal ContentCatalog? LootContent { get; set; }

    internal bool HasPendingInventoryPushes => _pendingLoot.Count > 0;

    // Rolls the killed enemy's loot table for the killer and drops it on the ground, claimed by the killer.
    // Never blocks the tick: an inventory that is not loaded is skipped (Ensure would load it
    // synchronously, which can flush the write queue), and the grant uses the character key, never the
    // display name. A kill by a dead player or after leaving cannot get here: the action is rejected or
    // the session purged first. A full backpack changes nothing: the items lie on the ground like any other
    // kill's. deathPosition is where the enemy died.
    internal void GrantLoot(PlayerSessionId killer, string enemyKind, int enemyActorId, ulong tick, Vector3 deathPosition)
    {
        if (!_sessions.TryGet(killer, out ConnectedPlayer? player) || player == null || !player.IsSpawned)
        {
            return;
        }

        string characterKey = player.CharacterKey.Value;
        if (!_inventory.IsLoaded(characterKey))
        {
            NetworkDiagnosticsLog.Write("server.loot.skipped", $"reason=inventory-not-loaded kind={enemyKind}");
            return;
        }

        // Gold does not depend on the loot table; a kind without one still pays (M3).
        GrantKillGold(killer, enemyKind, enemyActorId, tick, StableHash.Of(killer.Value));

        ContentCatalog content = LootContent ?? ContentCatalog.Shipped;
        if (!content.TryGetEnemy(enemyKind, out EnemyTemplate? template)
            || template.LootTable is not { } tableKey
            || !content.TryGetLootTable(tableKey, out LootTable? table))
        {
            return;
        }

        ulong sourceHash = StableHash.Of(killer.Value);
        ulong sourceId = Seed.FromInt(enemyActorId);
        for (int dropIndex = 0; dropIndex < table.Drops; dropIndex++)
        {
            ItemRollSeed seed = new(SimulationSeed, tick, sourceHash, sourceId, dropIndex);
            if (!LootRoller.TryRoll(table, in seed, out LootDrop drop))
            {
                continue;
            }

            // Every rolled drop lies on the ground, claimed by the killer for GroundClaimTicks, and is picked up
            // with an explicit intent (E or a label click): nothing goes into the backpack here, whether it has
            // room or not. At the 256-item ground cap a drop evicts the oldest unclaimed item, then the oldest
            // (PlayerInventoryService.PlaceOnGround), exactly as the overflow drops did.
            bool landed = _inventory.TryDropRolled(
                drop.ItemKind,
                drop.Rarity,
                in seed,
                DropPosition(deathPosition, dropIndex),
                characterKey,
                player.ActorId,
                tick);
            if (!landed)
            {
                NetworkDiagnosticsLog.Write("server.loot.skipped", $"reason=ground-drop-failed kind={enemyKind}");
            }

            // "Lost" means "went to the ground" now; Gone means it did not even land.
            AddLootNotice(killer, drop, lost: true, inventoryChanged: false, gone: !landed);
        }
    }

    // The highest a drop may stand above (or below) the reference height it is snapped from. Kill drops and
    // /dev drops share it: a ring point on a pillar falls back, one on a one-block step snaps onto the step.
    internal const float DropSnapMaxRise = 1.5f;

    // The ring position, snapped to a surface a body can stand on within DropSnapMaxRise of the death height. When
    // that point is refused (rock, a void, a cliff, outside the map), the same ring angle at smaller radii is tried
    // (SnapDropSteps), and last the death position itself, which is known to be standable. A drop is never
    // returned at a point that was not checked, and a kill's drops stay spread out wherever the floor allows it.
    private Vector3 DropPosition(Vector3 deathPosition, int dropIndex)
    {
        Vector3 ring = RingPosition(deathPosition, dropIndex);
        return SnapDrop(deathPosition, ring.X, ring.Z);
    }

    // The ring-radius fractions tried, from the full ring point (0.7 m on the kill ring, then 0.5 m and 0.3 m)
    // down to the reference x/z itself.
    private static readonly float[] SnapDropSteps = [1f, 0.7f, 0.4f, 0f];

    // Snaps (x, z) to standable ground within DropSnapMaxRise of reference.Y; else steps that point toward the
    // reference x/z (the last step is the reference x/z). When even that fails -- the reference is in the air (a
    // body centre, a flyer, an enemy over a fresh crater) or in a pocket too tight for a body -- straight down onto
    // the first solid cell under the reference, so a drop never floats and never jumps to a hilltop above; the raw
    // reference only when it is itself inside a solid cell or has nothing under it.
    internal Vector3 SnapDrop(Vector3 reference, float x, float z)
    {
        for (int i = 0; i < SnapDropSteps.Length; i++)
        {
            float t = SnapDropSteps[i];
            float px = reference.X + ((x - reference.X) * t);
            float pz = reference.Z + ((z - reference.Z) * t);
            if (TryFindStandable(px, pz, reference.Y, out Vector3 standable)
                && MathF.Abs(standable.Y - reference.Y) <= DropSnapMaxRise)
            {
                return standable;
            }
        }

        return FloorUnder(reference);
    }

    private Vector3 FloorUnder(Vector3 reference)
    {
        var map = Map;
        int cellX = (int)MathF.Floor(reference.X);
        int cellZ = (int)MathF.Floor(reference.Z);
        int top = Math.Min((int)MathF.Floor(reference.Y), map.Height - 1);
        if (!float.IsFinite(reference.Y) || top < 0 || IsSolidCell(map, cellX, top, cellZ))
        {
            return reference;
        }

        for (int y = top - 1; y >= 0; y--)
        {
            if (IsSolidCell(map, cellX, y, cellZ))
            {
                return new Vector3(reference.X, y + 1f, reference.Z);
            }
        }

        return reference;
    }

    // Drops of one kill spread on a small ring around the death position (golden angle, so any count
    // stays apart), so they can be told apart and clicked.
    private static Vector3 RingPosition(Vector3 center, int dropIndex)
    {
        const float radius = 0.7f;
        float angle = dropIndex * 2.3999632f;
        return new Vector3(center.X + (MathF.Cos(angle) * radius), center.Y, center.Z + (MathF.Sin(angle) * radius));
    }

    // Marks the session's inventory as changed so the next drain sends a fresh snapshot, with no notice
    // (a trade or a quest turn-in changed the bag).
    internal void MarkInventoryPush(PlayerSessionId session)
    {
        if (!_pendingLoot.TryGetValue(session, out PendingLoot? pending))
        {
            pending = new PendingLoot();
            _pendingLoot[session] = pending;
        }

        pending.InventoryChanged = true;
    }

    internal void AddLootNotice(PlayerSessionId session, LootDrop drop, bool lost, bool inventoryChanged, bool gone = false)
    {
        if (!_pendingLoot.TryGetValue(session, out PendingLoot? pending))
        {
            pending = new PendingLoot();
            _pendingLoot[session] = pending;
        }

        pending.InventoryChanged |= inventoryChanged;
        string name = ContentCatalog.Shipped.TryGetItem(drop.ItemKind, out ItemDefinition? definition)
            ? definition.DisplayName
            : drop.ItemKind;
        LootNotice notice = new(name, drop.Rarity, lost, gone);
        if (pending.Notices.Count < InventoryPushMessage.MaxNotices)
        {
            pending.Notices.Add(notice);
            return;
        }

        // Full: a lost notice (the player must learn a drop was lost or left on the ground) replaces the LAST ordinary
        // one, because the client shows only the tail of a push (LootFeedbackSystem.MaxLines); anything
        // else is dropped. Either way the drop is logged. Only reached past the cap.
        string? replaced = null;
        if (lost)
        {
            for (int i = pending.Notices.Count - 1; i >= 0; i--)
            {
                if (!pending.Notices[i].Lost)
                {
                    replaced = pending.Notices[i].ItemDisplayName;
                    pending.Notices[i] = notice;
                    break;
                }
            }
        }

        NetworkDiagnosticsLog.WriteEvery(
            "server.loot.notice-dropped",
            NoticeDroppedLogInterval,
            "server.loot.notice-dropped",
            (session.Value, drop.ItemKind, lost, replaced),
            static state => $"session={state.Value} item={state.ItemKind} lost={state.lost} replaced={state.replaced ?? "none"}");
    }

    private static readonly TimeSpan NoticeDroppedLogInterval = TimeSpan.FromMilliseconds(200);

    // Moves every session's pending loot into destination as one push each (the snapshot is built once
    // per session however many items it gained) and clears the pending state. Called by the host after
    // the tick, in an unspecified session order: each push goes to its own connection. A session whose
    // id is in heldSessionIds keeps its pending loot for a later drain (the host holds a push back
    // while an older inventory result of that session is still queued); other sessions drain as usual.
    internal void DrainInventoryPushesInto(
        List<SessionInventoryPush> destination,
        HashSet<string>? heldSessionIds = null)
    {
        ArgumentNullException.ThrowIfNull(destination);
        List<PlayerSessionId>? drained = null;
        foreach ((PlayerSessionId session, PendingLoot pending) in _pendingLoot)
        {
            if (heldSessionIds != null && heldSessionIds.Contains(session.Value))
            {
                continue;
            }

            PlayerInventorySnapshot? snapshot = null;
            if (pending.InventoryChanged
                && _sessions.TryGet(session, out ConnectedPlayer? player)
                && player != null
                && _inventory.IsLoaded(player.CharacterKey.Value))
            {
                snapshot = _inventory.BuildSnapshot(player.CharacterKey.Value);
            }

            destination.Add(new SessionInventoryPush(
                session,
                new InventoryPushMessage(snapshot, pending.Notices.ToArray())));
            if (heldSessionIds != null && heldSessionIds.Count > 0)
            {
                (drained ??= new List<PlayerSessionId>()).Add(session);
            }
        }

        if (heldSessionIds == null || heldSessionIds.Count == 0)
        {
            _pendingLoot.Clear();
            return;
        }

        if (drained != null)
        {
            for (int i = 0; i < drained.Count; i++)
            {
                _pendingLoot.Remove(drained[i]);
            }
        }
    }
}
