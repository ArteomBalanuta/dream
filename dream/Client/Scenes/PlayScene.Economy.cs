using Vector3 = OpenTK.Mathematics.Vector3;
using Dream.Client.Replication;
using Dream.Multiplayer.Protocol;
using Dream.Multiplayer.Sessions;
using Dream.Rendering.Hud;
using Dream.Rendering.Ui;
using Dream.Simulation.Inventory;
using Dream.Simulation.Players;
using Dream.Simulation.World;
using OpenTK.Windowing.GraphicsLibraryFramework;

namespace Dream.Client.Scenes;

// M3 on the client: ground items, content NPCs, the E key and the vendor window's state. The server is
// the authority for all of it; this side keeps what it was told, shows it, and sends one intent per
// pick. The fields are filled by their parameterless constructors in the headless play scene.
public partial class PlayScene
{
    private readonly ClientGroundItemCache _groundItems = new();
    private readonly ClientNpcCache _npcs = new();
    private readonly VendorHudState _vendorHud = new();
    private bool _wasInteractKeyPressed;

    // A vendor window closes when the player walks this far past the server's interact range.
    private const float VendorCloseMargin = 1f;

    // The local player's actor id as the SERVER numbers it (ground item claims use it), learned from
    // the join list and snapshots by session id. The client registry's own id is 1 on every client, so
    // it is only the fallback before the first list that names the player. 0 once the session ends.
    private int _serverLocalActorId;

    private int LocalActorId => _serverLocalActorId != 0 ? _serverLocalActorId : _runtime.Player.Combatant.Actor.Id;

    private ulong EstimatedServerTick => (ulong)Math.Max(0d, _serverTickClock.EstimatedTick);

    private void DrawEconomyEntities(Camera camera, float deltaTime) =>
        _render.DrawWorldEntities(
            camera,
            _groundItems,
            _npcs,
            _vendorHud,
            _runtime.Player.GetWorldPosition(),
            LocalActorId,
            EstimatedServerTick,
            ResolveHintTarget(),
            deltaTime);

    private void SendEconomyIntent(IPlayerActionPayload payload) =>
        _remoteClient.QueuePlayerAction(new PlayerActionMessage(
            new PlayerSessionId(_remoteClient.SessionId),
            _actionSequences.NextActionSequence(),
            payload));

    // Once a frame, outside chat: closes the vendor window when it no longer fits (left the range, died,
    // lost the session, closed the inventory), ends a dead session's lists, and fires E. Esc closes it
    // through PressEscape (TryCloseNpcWindows), before the pause menu.
    private void HandleInteractKey(KeyboardState keyboardState)
    {
        _pickupSentThisFrame = 0;
        UpdateEconomyState();
        bool pressed = keyboardState.IsKeyDown(Keys.E);
        bool edge = pressed && !_wasInteractKeyPressed;
        _wasInteractKeyPressed = pressed;
        if (edge && _settings.CurrentRuntimeState.AllowGameplayInput)
        {
            TryInteractWithNearest();
        }
    }

    // The vendor window, an NPC dialogue or a trade, whichever is open, closes; true when one did.
    private bool TryCloseNpcWindows()
    {
        if (_vendorHud.IsOpen)
        {
            _vendorHud.Close();
            return true;
        }

        if (_questHud.DialogueOpen)
        {
            _questHud.CloseDialogue();
            return true;
        }

        if (_tradeHud.IsOpen)
        {
            CancelTradeFromHere();
            return true;
        }

        return false;
    }

    internal void UpdateEconomyState()
    {
        if (!_remoteClient.IsConnected)
        {
            // The session is over: nothing on the ground or at a vendor belongs to it any more.
            _serverLocalActorId = 0;
            _groundItems.Clear();
            _npcs.Clear();
            _vendorHud.Close();
            return;
        }

        if (!_vendorHud.IsOpen)
        {
            return;
        }

        if (_deathTracker.IsDead
            || !_settings.InventoryVisible
            || !_npcs.TryGet(_vendorHud.NpcActorId, out ClientNpc npc)
            || HorizontalDistance(_runtime.Player.GetWorldPosition(), npc.Position) > ClientNpcCache.InteractRange + VendorCloseMargin)
        {
            _vendorHud.Close();
        }
    }

    // E: do what the hover hint offers (talk to the hovered NPC, pick up the hovered item); with nothing
    // usable hovered, talk to the nearest NPC in range, else pick up the nearest free ground item in range.
    // One intent; the server decides. False when there was nothing to act on.
    internal bool TryInteractWithNearest()
    {
        HoverTargetId target = ResolveInteractTarget();
        switch (target.Kind)
        {
            case HoverKind.Npc:
                SendEconomyIntent(new NpcInteractIntent((int)target.Id));
                return true;
            case HoverKind.GroundItem:
                SendGroundPickup(target.Id);
                return true;
            default:
                return false;
        }
    }

    // What E acts on now: nothing without a session or while dead.
    internal HoverTargetId ResolveInteractTarget() =>
        !_remoteClient.IsConnected || _deathTracker.IsDead
            ? HoverTargetId.None
            : ChooseInteractTarget(
                _hover.Current,
                _npcs,
                _groundItems,
                _runtime.Player.GetWorldPosition(),
                LocalActorId,
                EstimatedServerTick);

    // What the world labels offer E for: also nothing while E itself is ignored (settings menu, chat).
    internal HoverTargetId ResolveHintTarget() =>
        _settings.CurrentRuntimeState.AllowGameplayInput && !_chatInput.IsTyping
            ? ResolveInteractTarget()
            : HoverTargetId.None;

    // The NPC or ground item E acts on, or None. The hovered one counts under the hint providers' own
    // conditions (still cached, in horizontal range, not claimed by another), so hint and key agree.
    internal static HoverTargetId ChooseInteractTarget(
        HoverTargetId hovered,
        ClientNpcCache npcs,
        ClientGroundItemCache ground,
        Vector3 position,
        int localActorId,
        ulong serverTick)
    {
        const float talk = ClientNpcCache.InteractRange;
        const float reach = ClientGroundItemCache.PickupRange;

        if (hovered.Kind == HoverKind.Npc
            && hovered.Id is >= int.MinValue and <= int.MaxValue
            && npcs.TryGet((int)hovered.Id, out ClientNpc aimed)
            && ClientGroundItemCache.HorizontalDistanceSquared(position, aimed.Position) <= talk * talk)
        {
            return hovered;
        }

        if (hovered.Kind == HoverKind.GroundItem
            && ground.TryGet(hovered.Id, out ClientGroundItem pointed)
            && !ClientGroundItemCache.IsHeldBack(in pointed, localActorId, serverTick)
            && ClientGroundItemCache.HorizontalDistanceSquared(position, pointed.Position) <= reach * reach)
        {
            return hovered;
        }

        if (npcs.TryGetNearest(position, talk, out ClientNpc npc))
        {
            return new HoverTargetId(HoverKind.Npc, npc.ActorId);
        }

        return ground.TryGetNearest(position, reach, localActorId, serverTick, out ClientGroundItem item)
            ? new HoverTargetId(HoverKind.GroundItem, item.ItemInstanceId)
            : HoverTargetId.None;
    }

    // E and a label click on the same item in one frame would send two pickups, and the second one comes back
    // "gone". Only that is suppressed: the id sent this frame is remembered and forgotten at the next frame
    // (HandleInteractKey runs once a frame), so a retry after a refusal goes out at once.
    private long _pickupSentThisFrame;

    private void SendGroundPickup(long itemInstanceId)
    {
        if (_pickupSentThisFrame == itemInstanceId)
        {
            return;
        }

        _pickupSentThisFrame = itemInstanceId;
        SendEconomyIntent(new GroundPickupIntent(itemInstanceId));
    }

    // The HUD's economy picks of one frame, one intent each. The vendor picks need the window to be
    // open; a buy must name something the open vendor sells.
    internal void ApplyEconomyRequest(in HudInteractionRequest request)
    {
        if (request.CloseVendor)
        {
            _vendorHud.Close();
        }

        if (request.GroundPickupId is long groundId && groundId > 0)
        {
            SendGroundPickup(groundId);
        }

        if (request.InteractActorId is int npcId)
        {
            SendEconomyIntent(new NpcInteractIntent(npcId));
        }

        if (request.Vendor is VendorHudAction action && _vendorHud.IsOpen)
        {
            if (action.Kind == VendorHudActionKind.Buy && _vendorHud.SellsKind(action.ItemKind))
            {
                SendEconomyIntent(new VendorBuyIntent(_vendorHud.NpcActorId, action.ItemKind!));
            }
            else if (action.Kind == VendorHudActionKind.Sell && action.ItemInstanceId > 0 && (uint)action.SlotIndex < HudViewSlotLimit)
            {
                SendEconomyIntent(new VendorSellIntent(_vendorHud.NpcActorId, action.SlotIndex, action.ItemInstanceId));
            }
        }
    }

    private const uint HudViewSlotLimit = BagGrid.CellCount;

    // The answer to NpcInteractIntent. Wire data is hostile: the NPC must be one the client knows and
    // is near, the stock is capped and each line must name a shipped item at a sane price.
    private void ApplyVendorOpened(VendorOpenedResult? result)
    {
        if (result is null
            || _deathTracker.IsDead
            || !_npcs.TryGet(result.NpcActorId, out ClientNpc npc)
            || HorizontalDistance(_runtime.Player.GetWorldPosition(), npc.Position) > ClientNpcCache.InteractRange + VendorCloseMargin
            || _settings.SettingsVisible)
        {
            return;
        }

        List<VendorStockLine> lines = new(VendorHudState.MaxStock);
        IReadOnlyList<VendorStockEntry>? stock = result.Stock;
        int seen = Math.Min(stock?.Count ?? 0, VendorHudState.MaxStock * 4);
        for (int n = 0; n < seen && lines.Count < VendorHudState.MaxStock; n++)
        {
            VendorStockEntry entry = stock![n];
            if (entry.Price <= 0
                || entry.Price > InventoryConstants.MaxGold
                || !ClientGroundItemCache.TryResolveName(entry.ItemKind, out string name)
                || lines.Exists(line => string.Equals(line.ItemKind, entry.ItemKind, StringComparison.Ordinal)))
            {
                continue;
            }

            lines.Add(new VendorStockLine(entry.ItemKind, name, entry.Price));
        }

        // The window sits over the inventory: it opens it.
        if (!_settings.InventoryVisible)
        {
            _settings.ToggleInventory();
        }

        string title = string.IsNullOrWhiteSpace(result.DisplayName) ? npc.DisplayName : ClientNpcCache.CleanName(result.DisplayName);
        _vendorHud.Open(npc.ActorId, title, System.Runtime.InteropServices.CollectionsMarshal.AsSpan(lines));
    }

    private static float HorizontalDistance(Vector3 a, Vector3 b) =>
        MathF.Sqrt(ClientGroundItemCache.HorizontalDistanceSquared(a, b));
}
