using Vector3 = OpenTK.Mathematics.Vector3;
using Dream.Client.Audio;
using Dream.Client.Networking;
using Dream.Client.Replication;
using Dream.Multiplayer.Diagnostics;
using Dream.Multiplayer.Protocol;
using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Rendering.Effects;
using Dream.Rendering.Equipment;
using Dream.Client.Input;
using Dream.Multiplayer.Sessions;
using Dream.Rendering.Ui;
using Dream.Rendering.Ui.Menu;
using Dream.Rendering.Ui.Panels;
using Dream.Rendering.ViewModels;
using OpenTK.Windowing.GraphicsLibraryFramework;
using Dream.Simulation.Combat;
using Dream.Simulation.Content;
using Dream.Simulation.Enemies;
using Dream.Simulation.Inventory;
using Dream.Simulation.Players;
using Dream.Simulation.Runtime;
using Dream.Simulation.World;

namespace Dream.Client.Scenes;

public partial class PlayScene
{
    // Made-up players for a capture; none until a capture step asks for them.
    private readonly CaptureCrowd _captureCrowd = new();

    // M1-B chat. Each scene binds a fresh state to the classic HUD, so a new scene starts empty.
    private readonly ChatInput _chatInput = BindNewChat();

    private static ChatInput BindNewChat()
    {
        ChatHudState state = new();
        ClassicHud.Chat = state;
        return new ChatInput(state);
    }

    // The window's text event (Game.OnTextInput); dropped unless the chat line is open.
    public void QueueTextInput(uint unicode) => _chatInput.QueueTextInput(unicode);

    // The system clipboard, set by Game once the scene exists (the same instance the menu uses). Null
    // leaves Ctrl+V doing nothing rather than throwing, which is what a headless or test scene wants.
    public IMenuClipboard? Clipboard
    {
        get => _chatInput.Clipboard;
        set => _chatInput.Clipboard = value;
    }

    // Called once a frame before the global keys. True when chat used the frame's keys.
    private bool HandleChatInput(KeyboardState keyboardState)
    {
        // The party and trade slash commands send player actions (M5).
        _chatInput.SendAction = SendEconomyIntent;
        bool connected = _remoteClient.IsConnected;
        bool canOpen = connected && _settings.CurrentRuntimeState.AllowGameplayInput;
        bool used = _chatInput.Update(keyboardState, canOpen, _remoteClient.QueueChat);
        if (_chatInput.State.OnlineVisible)
        {
            FillOnlineList();
        }

        return used;
    }

    // Only for the frames Tab is held; reads the roster built from the snapshot actor cache.
    private void FillOnlineList()
    {
        List<string> online = _chatInput.State.Online;
        online.Clear();
        IReadOnlyList<PlayerRosterEntry> roster = _scenePresenter.BuildPlayerRoster();
        for (int i = 0; i < roster.Count && online.Count < ChatHudState.MaxOnlineNames; i++)
        {
            string name = ChatHudState.Sanitize(roster[i].DisplayName, ChatHudState.MaxNameChars);
            online.Add(name.Length == 0 ? "?" : name);
        }
    }

    // While chat has the keys the global toggles (Esc, V, F3) must not fire, and must not fire
    // late from a key still held when the line closes.
    private void HandleGlobalInputUnlessTyping(KeyboardState keyboardState)
    {
        UpdateMultiplayerHud();
        if (HandleChatInput(keyboardState))
        {
            _wasSettingsTogglePressed = keyboardState.IsKeyDown(Keys.Escape);
            _wasInventoryTogglePressed = keyboardState.IsKeyDown(Keys.V);
            _wasAdminHudTogglePressed = keyboardState.IsKeyDown(Keys.F3);
            _wasInteractKeyPressed = keyboardState.IsKeyDown(Keys.E);
            // A digit still held when the line closes is not a press.
            _quickbarKeysDown = QuickbarInput.ReadMask(keyboardState);
            return;
        }

        // E (interact) and 1..6 (quickbar) before the global keys; Esc goes through PressEscape.
        HandleInteractKey(keyboardState);
        HandleQuickbarKeys(keyboardState);
        HandleGlobalInput(keyboardState);
    }

    public void ApplyReplicatedMessage(IServerToClientMessage message)
    {
        // M5, M6 and M8: owner-only pushes. None is a routed kind; each only feeds its own HUD state.
        if (message is ServerPartyState party)
        {
            ApplyPartyState(party);
            return;
        }

        if (message is ServerTradeState trade)
        {
            ApplyTradeState(trade);
            return;
        }

        if (message is ServerQuestLog questLog)
        {
            ApplyQuestLog(questLog);
            return;
        }

        if (message is ServerPlayerProgress progress)
        {
            ApplyOwnerProgress(progress);
            return;
        }

        if (message is ServerChatMessage chat)
        {
            // Not a routed kind: it only feeds the chat log, as plain clamped text.
            if (_captureDevRepliesPending > 0 && HudCaptureDevStep.IsReply(chat.Channel, chat.Text))
            {
                // A capture dev: step is waiting on the server's [dev] replies (test-only path).
                Console.WriteLine(HudCaptureDevStep.FormatReplyLog(_captureDevLine!, chat.Text));
                // A refusal of the whole line is the only reply there will be: stop waiting for the rest.
                if (HudCaptureDevStep.IsWholeLineRefusal(chat.Channel, chat.Text))
                {
                    _captureDevRepliesPending = 0;
                }
                else
                {
                    _captureDevRepliesPending--;
                }

                if (_captureDevRepliesPending == 0)
                {
                    _captureIdleFrames = Math.Min(_captureIdleFrames, HudCaptureDevStep.SettleAfterReplyFrames);
                }
            }

            _chatInput.State.AddServerMessage(chat.Channel, chat.From, chat.Text);
            return;
        }

        if (message is ServerWorldClockMessage worldClock)
        {
            // Not a routed kind: the server moved its world clock (the /dev tod jump), so re-anchor the sky.
            _worldClock.ApplyJump(worldClock.Anchor);
            return;
        }

        if (message is ServerGroundItems groundItems)
        {
            // Not a routed kind either: it only feeds the ground list, which validates every entry.
            _groundItems.Apply(groundItems);
            return;
        }

        if (message is ServerPlayerVitals vitals)
        {
            // Not a routed kind either: mana and cooldowns for the quickbar, clamped by the state.
            _quickbarHud.ApplyVitals(vitals);
            return;
        }

        _clientProtocol.ApplyServerMessage(message);
        if (message is JoinAcceptedMessage joinAcceptedMessage)
        {
            NetworkDiagnosticsLog.Write(
                "client.apply.join",
                $"local={_remoteClient.SessionId} {NetworkDiagnosticsLog.DescribeJoin(joinAcceptedMessage)}");
            try
            {
                ClientJoinAcceptedApplier.ApplyToRuntime(_runtime, joinAcceptedMessage, _remoteClient.WorldTransferLimits);
            }
            catch (UnsupportedWorldException ex)
            {
                // A world this client cannot host: the session ends with a readable reason.
                _remoteClient.EndSessionWithReason(ex.Message, RemoteClientSession.UnsupportedWorldLogEvent);
                return;
            }
            catch (InvalidDataException ex)
            {
                // A payload that contradicts its own header (for example a size mismatch).
                _remoteClient.EndSessionWithReason(ex.Message, RemoteClientSession.ProtocolErrorLogEvent);
                return;
            }

            // A join starts a new session: no chat lines or half-typed text from the one before.
            _chatInput.State.Clear();
            _captureCrowd.Clear();
            _predictionReconciler.Reset();
            _serverTickClock.Reset(joinAcceptedMessage.CurrentServerTick);
            // A jump that overtook a chunked join stays (ApplyJoin keeps the newer anchor on the same timeline).
            _worldClock.ApplyJoin(joinAcceptedMessage.WorldClock);

            ClientJoinAcceptedApplier.ApplyToPresenter(_scenePresenter, joinAcceptedMessage);
            // The presenter just released every enemy interpolation buffer of the old world; the
            // renderer's render-only death linger has to go the same way. Its enemies did not die,
            // they ceased, and a linger left standing would start a death clip for every one of
            // them, frozen at its old-world matrix and casting shadows in the new world.
            // (_render is null only in a headless scene, which draws nothing.)
            _render?.Enemies.ClearDeathLinger();
            // A new session shows no mana, cooldowns or bar from the one before; the join's inventory
            // brings the bar, and the first vitals message the mana.
            _quickbarHud.Clear();
            ApplyInventorySnapshot(joinAcceptedMessage.Inventory);
            // A join starts a new timeline; its own actor list counts, so a join while dead shows
            // the overlay at once instead of at the first snapshot.
            _deathTracker.Reset();
            _lootFeedback.Clear();
            // A new session shows no vendor from the one before. The ground list is not reset here:
            // its own Reset message does that, and deltas may already have arrived.
            _vendorHud.Close();
            _npcs.ApplyActors(joinAcceptedMessage.EffectiveInitialActors);
            ObserveLocalDeath(joinAcceptedMessage.EffectiveInitialActors, joinAcceptedMessage.CurrentServerTick);
            LogPresenterDiagnostics("join");
            _readiness.ObserveJoinApplied();
        }
        else if (message is ServerSnapshotMessage snapshotMessage)
        {
            if (NetworkDiagnosticsLog.IsEnabled)
            {
                RefreshDiagnosticsKeys();
                NetworkDiagnosticsLog.WriteEvery(
                    _snapshotLogKey,
                    DiagnosticsLogInterval,
                    "client.apply.snapshot",
                    (SessionId: _remoteClient.SessionId, snapshotMessage.Snapshot),
                    static state => $"local={state.SessionId} {NetworkDiagnosticsLog.DescribeSnapshot(state.Snapshot)}");
            }

            PlayWorldMutationSounds(snapshotMessage.Snapshot);
            // A resync the client cannot host (for example a stored world of other dimensions) ends the
            // session with a readable reason instead of the exception escaping the frame.
            if (!RemoteWorldMutationApplier.TryApplySnapshotToRuntime(
                    _runtime,
                    snapshotMessage.Snapshot,
                    _endSessionAsProtocolError ??= reason => _remoteClient.EndSessionWithReason(reason, RemoteClientSession.ProtocolErrorLogEvent)))
            {
                return;
            }

            RequestWorldResyncIfOutOfSync(snapshotMessage.Snapshot);
            ClientCorrectionApplier.ApplySnapshotToRuntime(
                _runtime,
                snapshotMessage.Snapshot,
                _remoteClient.SessionId,
                _predictionReconciler);
            _readiness.ObserveSnapshotApplied();
            // Add or update first so an enemy that spawned and was hit in this snapshot exists, then
            // damage, then remove: the killing blow's target is still in the registry while its number
            // resolves. All three still run before the presenter.
            RemoteEnemyStateApplier.AddOrUpdateEnemies(_runtime.Enemies, snapshotMessage.Snapshot.Actors);
            ClientSnapshotDamageApplier.ApplyToRuntime(_runtime, _events, snapshotMessage.Snapshot, _scenePresenter);
            // Takes the whole snapshot, not just its actor list: an actor the cache withheld as stale
            // is missing from the list without having left, and is kept. An enemy that really died or
            // left is still dropped, even on a snapshot that withholds other actors.
            RemoteEnemyStateApplier.RemoveAbsentEnemies(_runtime.Enemies, snapshotMessage.Snapshot);
            _diagnostics.RecordSnapshotApplied(snapshotMessage.Snapshot, _remoteClient.SessionId);

            _serverTickClock.Observe(snapshotMessage.Snapshot.ServerTick);
            // A capture's crowd is for the presenter alone; every other reader keeps what was received.
            _scenePresenter.ApplySnapshot(_captureCrowd.AddTo(snapshotMessage.Snapshot, _runtime.Map));
            if (!ClientSnapshotActorCompleteness.WithholdsActors(snapshotMessage.Snapshot))
            {
                // ApplyActors rebuilds the whole NPC list from the snapshot, with no per-actor way in,
                // so an incomplete snapshot would clear every NPC it does not name. The NPCs keep the
                // last complete snapshot's positions until the next one; they do not move.
                _npcs.ApplyActors(snapshotMessage.Snapshot.Actors);
            }

            ObserveLocalDeath(snapshotMessage.Snapshot.Actors, snapshotMessage.Snapshot.ServerTick);
            // A peer's casts only: pass the raw server id, not LocalActorId, which falls back to a local id.
            ClientSnapshotCastApplier.Apply(_events, snapshotMessage.Snapshot, _serverLocalActorId);
            LogPresenterDiagnostics("snapshot");
        }
        else if (message is InventoryPushMessage pushMessage)
        {
            ApplyInventoryPush(pushMessage);
        }
        else if (message is ServerActionMessage actionMessage)
        {
            if (NetworkDiagnosticsLog.IsEnabled)
            {
                NetworkDiagnosticsLog.Write(
                    "client.apply.action",
                    $"local={_remoteClient.SessionId} resultSession={actionMessage.Result.SessionId} " +
                    $"seq={actionMessage.Result.ActionSequence} accepted={actionMessage.Result.Accepted} " +
                    $"payload={actionMessage.Result.Payload?.GetType().Name ?? "none"}");
            }

            _actionSequences.ObserveActionResult(actionMessage.Result);
            ShowActionNumber(actionMessage.Result);
            bool resultTargetsLocalSession = string.Equals(
                actionMessage.Result.SessionId,
                _remoteClient.SessionId,
                StringComparison.Ordinal);
            ClientAuthoritativeActionApplier.ApplyActionResult(
                _runtime,
                _events,
                actionMessage.Result,
                _remoteClient.SessionId,
                _diagnostics);
            if (resultTargetsLocalSession && actionMessage.Result.Correction?.CorrectedPosition != null)
            {
                // A rejected-action correction hard-snaps the player, so earlier predictions no longer apply.
                _predictionReconciler.Reset();
            }

            if (resultTargetsLocalSession && actionMessage.Result.Payload is InventoryChangedResult inventoryChanged)
            {
                ApplyInventorySnapshot(inventoryChanged.Inventory);
            }
            else if (resultTargetsLocalSession && actionMessage.Result.Payload is VendorOpenedResult vendorOpened)
            {
                ApplyVendorOpened(vendorOpened);
            }
            else if (resultTargetsLocalSession && actionMessage.Result.Payload is NpcDialogueResult dialogue)
            {
                ApplyNpcDialogue(dialogue);
            }
            else if (resultTargetsLocalSession && actionMessage.Result.Accepted
                && actionMessage.Result.Payload is AbilityUsedResult used)
            {
                // Own cast only: AbilityUsedResult is unicast to the caster, and only an accepted cast gets here.
                // An accepted MeleeArc cast plays the cleave swing on the local avatar; remote casters
                // get theirs from the snapshot's cast event.
                if (ContentCatalog.Shipped.TryGetSkill(used.Key, out SkillDefinition? cast) && cast.Kind == SkillKind.MeleeArc)
                {
                    _localSkillSwingSerial++;
                }

                OnLocalSkill(used.Key, _runtime.Player.Camera.HorizontalForward);

                // The effect is aimed with the camera; the server resolves the cast on its own ray.
                ClientSkillCastPublisher.Publish(
                    _events,
                    used,
                    _runtime.Player.GetWorldPosition(),
                    _runtime.Player.Camera.HorizontalForward,
                    LocalActorId);
            }
        }
    }

    // The player's own heal over the player, or a miss over the enemy that was attacked or pointed at.
    private void ShowActionNumber(AuthoritativeActionResult result)
    {
        ActionNumber number = ActionNumberRule.Resolve(result, _remoteClient.SessionId, ContentCatalog.Shipped);
        if (number.Kind == ActionNumberKind.Heal)
        {
            // The client registry's id, which numbers are keyed by, not the server's LocalActorId.
            _combatFeedback.ShowHeal(
                _runtime.Player.Combatant.Actor.Id,
                _runtime.Player.Combatant.GetCombatAnchorWorldPosition(),
                number.Amount);
        }
        else if (number.Kind == ActionNumberKind.Miss)
        {
            EnemyActor? hovered = TryGetHoveredEnemy(out EnemyActor pointed) ? pointed : null;
            if (ActionNumberRule.MissTarget(_clickMove.Target, hovered) is { } enemy)
            {
                _combatFeedback.ShowMiss(enemy.Combatant.Actor.Id, enemy.Combatant.GetCombatAnchorWorldPosition());
            }
        }
    }

    // Feeds the respawn countdown from the local player's actor, if the list has it. A list without
    // it (a delta that left the player out) changes nothing.
    private void ObserveLocalDeath(IReadOnlyList<ActorSnapshot> actors, ulong serverTick)
    {
        string localSessionId = _remoteClient.SessionId;
        for (int i = 0; i < actors.Count; i++)
        {
            ActorSnapshot actor = actors[i];
            if (actor.Kind == CreatureKind.Player &&
                string.Equals(actor.SessionId, localSessionId, StringComparison.Ordinal))
            {
                _serverLocalActorId = actor.ActorId;
                _deathTracker.Observe(actor.IsAlive && actor.CurrentHealth > 0, serverTick);
                return;
            }
        }
    }

    // A server push after loot: the fresh inventory (when there is one), then the notices. It carries
    // no health or position and touches neither. Wire data is hostile: the notices are capped by the
    // feed, and the inventory goes through the same reader as every other snapshot.
    private void ApplyInventoryPush(InventoryPushMessage push)
    {
        if (push.Inventory is { } inventory)
        {
            ApplyInventorySnapshot(inventory);
        }

        _lootFeedback.AddNotices(push.Notices);
        if (push.Notices.Count > 0)
        {
            CurrentGameAudio.Instance.Play(SoundId.LootPickup);
        }
    }

    private void UpdateLoopbackRemotePlayerDebugState()
    {
        if (!_enableLoopbackRemotePlayers)
        {
            return;
        }

        Vector3 localPosition = _runtime.Player.GetWorldPosition();
        float orbit = (float)_clientPresentationTimeSeconds;
        Vector3 remoteOnePosition = localPosition + new Vector3(MathF.Cos(orbit) * 2.5f, 0f, 3.5f + MathF.Sin(orbit) * 1.5f);
        Vector3 remoteTwoPosition = localPosition + new Vector3(-2.5f, 0f, 3.5f + MathF.Cos(orbit * 0.5f) * 1.5f);

        ServerSnapshotEnvelope snapshot = new(
            _runtime.CurrentServerTick,
            new Dictionary<string, ulong>(),
            [
                new ActorSnapshot(
                    _runtime.Player.Combatant.Actor.Id,
                    CreatureKind.Player,
                    _runtime.LocalPlayerSessionId.Value,
                    localPosition,
                    _runtime.Player.Camera.Front,
                    _runtime.Player.Combatant.Health.CurrentHealth,
                    _runtime.Player.Combatant.Health.MaxHealth,
                    _runtime.Player.Combatant.Health.IsAlive,
                    null,
                    null,
                    "local-player"),
                new ActorSnapshot(
                    9001,
                    CreatureKind.Player,
                    "loopback-remote-1",
                    remoteOnePosition,
                    (-Vector3.UnitZ).Normalized(),
                    100,
                    100,
                    true,
                    null,
                    null,
                    "Loopback One",
                    VisualKey: LoopbackGalleryVisualKey(orbit, shieldOffset: 0),
                    Progression: null),
                new ActorSnapshot(
                    9002,
                    CreatureKind.Player,
                    "loopback-remote-2",
                    remoteTwoPosition,
                    (-Vector3.UnitZ).Normalized(),
                    100,
                    100,
                    true,
                    null,
                    null,
                    "Loopback Two",
                    VisualKey: LoopbackGalleryVisualKey(orbit, shieldOffset: 1))
            ],
            _runtime.InteractionMode,
            null,
            Array.Empty<WorldMutationDelta>(),
            Array.Empty<DamageEventDelta>());

        ApplyReplicatedMessage(new ServerSnapshotMessage(snapshot));
    }

    private static readonly EquipmentSlot[] GalleryWornSlots =
    [
        EquipmentSlot.Head, EquipmentSlot.Body, EquipmentSlot.Hands, EquipmentSlot.Feet,
        EquipmentSlot.Legs, EquipmentSlot.Back, EquipmentSlot.Companion,
    ];

    // A gallery for the loopback remote players: every 3 seconds each one holds the next known item
    // (the shields in the off hand) and wears the next known piece in every worn slot, so every mesh
    // can be looked at without the items, a vendor or a starter kit. The figures sit on different
    // offsets, and each slot on its own, so more of the catalog is visible at once.
    internal static string? LoopbackGalleryVisualKey(float seconds, int shieldOffset)
    {
        List<string> weapons = [];
        List<string> shields = [];
        foreach (string id in WeaponMeshCatalog.KnownVisualIds)
        {
            (WeaponMeshCatalog.IsShield(id) ? shields : weapons).Add(id);
        }

        int step = (int)(seconds / 3f);
        string? main = weapons.Count == 0 ? null : weapons[(step + (shieldOffset * 5)) % weapons.Count];
        string? off = shields.Count == 0 ? null : shields[(step + shieldOffset) % shields.Count];

        PlayerEquipmentVisuals visuals = new(main, off);
        for (int slotIndex = 0; slotIndex < GalleryWornSlots.Length; slotIndex++)
        {
            EquipmentSlot slot = GalleryWornSlots[slotIndex];
            string prefix = PlayerEquipmentVisuals.PrefixFor(slot);
            List<string> pieces = [];
            foreach (string id in ArmourMeshCatalog.KnownVisualIds)
            {
                if (id.StartsWith(prefix, StringComparison.Ordinal))
                {
                    pieces.Add(id);
                }
            }

            if (pieces.Count == 0)
            {
                continue;
            }

            string piece = pieces[(step + (shieldOffset * 3) + slotIndex) % pieces.Count];
            visuals = slot switch
            {
                EquipmentSlot.Head => visuals with { Head = piece },
                EquipmentSlot.Body => visuals with { Body = piece },
                EquipmentSlot.Hands => visuals with { Hands = piece },
                EquipmentSlot.Feet => visuals with { Feet = piece },
                EquipmentSlot.Legs => visuals with { Legs = piece },
                EquipmentSlot.Back => visuals with { Back = piece },
                _ => visuals with { Companion = piece },
            };
        }

        return PlayerEquipmentVisuals.Format(in visuals);
    }

    // visual id -> the light that item casts, built once from the SHIPPED CONTENT rather than from a
    // table of ids written out here, so it cannot drift from items.json. An id that no item carries
    // (and every worn id) is not in the map and casts nothing.
    private static readonly Lazy<Dictionary<string, HeldLightKind>> GalleryHeldLightByVisualId = new(() =>
    {
        Dictionary<string, HeldLightKind> map = new(StringComparer.Ordinal);
        foreach (ItemDefinition item in ContentCatalog.Shipped.Items)
        {
            if (item.HeldLight != HeldLightKind.None && !string.IsNullOrEmpty(item.VisualId))
            {
                map[item.VisualId] = item.HeldLight;
            }
        }

        return map;
    });

    // The light the gallery's DRAWN item casts. The gallery replaces what the local figure is drawn
    // holding but cannot replace the inventory, so without this the flame is resolved from the real
    // equipped item (the starter kit equips a torch in the off hand) while the hand is drawn holding
    // whatever the gallery picked. The flame then finds no lit item among the drawn visuals, falls
    // back to HeldLightAnchor.Body, and hangs in the air beside the figure in every frame - which is
    // exactly what every gallery capture showed. Debug mode only; the real path is untouched.
    internal static HeldLightKind LoopbackGalleryHeldLight(in PlayerEquipmentVisuals visuals)
    {
        return EquipmentSlots.ResolveHeldLight(
            GalleryHeldLight(visuals.MainHand), GalleryHeldLight(visuals.OffHand));
    }

    private static HeldLightKind GalleryHeldLight(string? visualId)
    {
        return visualId != null && GalleryHeldLightByVisualId.Value.TryGetValue(visualId, out HeldLightKind kind)
            ? kind
            : HeldLightKind.None;
    }

    public static bool ResolveLoopbackRemotePlayersEnabled()
    {
        string? value = Environment.GetEnvironmentVariable(LoopbackRemotePlayersEnvironmentVariable);
        return string.Equals(value, "1", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
    }

    private const double WorldResyncRequestCooldownSeconds = 2d;
    private double _lastWorldResyncRequestSeconds = double.NegativeInfinity;

    // A missed or rejected delta used to leave the client's world diverged until reconnect.
    private void RequestWorldResyncIfOutOfSync(ServerSnapshotEnvelope snapshot)
    {
        if (!RemoteWorldMutationApplier.IsWorldOutOfSync(_runtime, snapshot) ||
            _clientPresentationTimeSeconds - _lastWorldResyncRequestSeconds < WorldResyncRequestCooldownSeconds)
        {
            return;
        }

        _lastWorldResyncRequestSeconds = _clientPresentationTimeSeconds;
        ulong clientChecksum = WorldStateChecksum.Compute(_runtime.Map);
        NetworkDiagnosticsLog.Write(
            "client.world.resync-request",
            $"session={_remoteClient.SessionId} expected={snapshot.WorldChecksum} actual={clientChecksum} seq={snapshot.WorldChecksumSequence}");
        _remoteClient.QueueWorldResyncRequest(clientChecksum);
    }

    private readonly EquipmentLoadout _equipmentLoadout = new();

    // What the local player's inventory snapshot says to show: the visual of each hand and the one
    // held light. Built from the snapshot alone; the client reads no item catalog.
    internal readonly record struct EquipmentPresentation(
        string MainHandVisualId,
        string? OffHandVisualId,
        HeldLightKind HeldLight,
        PlayerEquipmentVisuals Visuals = default);

    // Fills the loadout (modifiers per slot) from the snapshot and returns the visuals and light.
    // The snapshot is the server's word and may be hostile: EquipmentLoadout skips non-finite values,
    // Percent modifiers and unknown stats and stops at 8 modifiers per slot, an unknown light is None, and a missing
    // or odd entry is an empty slot. It never throws.
    internal static EquipmentPresentation ReadEquipment(PlayerInventorySnapshot? inventory, EquipmentLoadout loadout)
    {
        loadout.Clear();
        if (inventory is not PlayerInventorySnapshot snapshot)
        {
            // Before the first snapshot the default loadout shows.
            return new EquipmentPresentation(ViewModelAssets.DefaultLoadout.HeldItemId, null, HeldLightKind.None);
        }

        HeldLightKind mainLight = HeldLightKind.None;
        HeldLightKind offLight = HeldLightKind.None;
        string mainVisual = ViewModelAssets.EmptyHeldItemId;
        string? offVisual = null;
        PlayerEquipmentVisuals worn = default;

        if (snapshot.EquippedSlot?.Item is InventoryItemSnapshot mainItem)
        {
            mainVisual = mainItem.VisualId ?? string.Empty;
            loadout.Set(EquipmentSlot.MainHand, mainItem.Modifiers!, flatOnly: true);
            mainLight = KnownLight(mainItem.HeldLight);
        }

        IReadOnlyList<InventorySlotSnapshot>? equipment = snapshot.Equipment;
        if (equipment is not null)
        {
            for (int i = 0; i < equipment.Count; i++)
            {
                InventorySlotSnapshot entry = equipment[i];
                // 100 is the main hand's own field; anything outside 101..103 is not a slot.
                if (entry.Item is not InventoryItemSnapshot item
                    || !EquipmentSlots.TryFromSlotIndex(entry.SlotIndex, out EquipmentSlot slot)
                    || slot == EquipmentSlot.MainHand)
                {
                    continue;
                }

                loadout.Set(slot, item.Modifiers!, flatOnly: true);
                // The local figure is dressed from this snapshot, never from a VisualKey.
                worn = WithWornVisual(worn, slot, item.VisualId);
                if (slot == EquipmentSlot.OffHand)
                {
                    offVisual = item.VisualId ?? string.Empty;
                    offLight = KnownLight(item.HeldLight);
                }
            }
        }

        PlayerEquipmentVisuals visuals = worn with
        {
            MainHand = PlayerEquipmentVisuals.Normalize(EquipmentSlot.MainHand, mainVisual),
            OffHand = PlayerEquipmentVisuals.Normalize(EquipmentSlot.OffHand, offVisual),
        };
        return new EquipmentPresentation(mainVisual, offVisual, EquipmentSlots.ResolveHeldLight(mainLight, offLight), visuals);
    }

    // Records one worn slot's normalized id (null for a slot the key does not carry or a wrong-slot id).
    internal static PlayerEquipmentVisuals WithWornVisual(PlayerEquipmentVisuals visuals, EquipmentSlot slot, string? visualId)
    {
        string? id = PlayerEquipmentVisuals.Normalize(slot, visualId);
        return slot switch
        {
            EquipmentSlot.Head => visuals with { Head = id },
            EquipmentSlot.Body => visuals with { Body = id },
            EquipmentSlot.Hands => visuals with { Hands = id },
            EquipmentSlot.Feet => visuals with { Feet = id },
            EquipmentSlot.Legs => visuals with { Legs = id },
            EquipmentSlot.Back => visuals with { Back = id },
            EquipmentSlot.Companion => visuals with { Companion = id },
            _ => visuals,
        };
    }

    private static HeldLightKind KnownLight(HeldLightKind light) =>
        Enum.IsDefined(light) ? light : HeldLightKind.None;

    private void ApplyInventorySnapshot(PlayerInventorySnapshot? inventory)
    {
        _inventory = inventory;
        _inventoryApplyCount++;
        _quickbarHud.ApplyInventory(inventory);
        EquipmentPresentation presentation = ReadEquipment(inventory, _equipmentLoadout);
        ObserveEquipmentForAudio(presentation);

        _runtime.Player.Combatant.ApplyEquipment(_equipmentLoadout);
        _viewModelController.SetHeldItem(presentation.MainHandVisualId);
        _viewModelController.SetOffHandItem(presentation.OffHandVisualId);
        // Read by CollectHeldLights (PlayScene.HeldLights.cs) each frame.
        _localHeldLight = presentation.HeldLight;
        // Before the first snapshot nothing is drawn in the hands; afterwards each hand shows its item.
        _localEquipmentVisuals = inventory is null ? default : presentation.Visuals;
        // Click-to-attack walks to a fraction of the main hand's reach before swinging.
        _clickMove.AttackReachMetres = WeaponReach.ForItemKind(inventory?.EquippedSlot?.Item?.ItemKind);
    }
}

// Up to eight made-up players who walk a circle, so a capture can see and time geared players without
// eight clients. They are drawn only: AddTo puts them into a copy of a snapshot for the presenter.
internal sealed class CaptureCrowd
{
    private const int MaxPlayers = 8;
    private const float Radius = 3f;

    // Ground is looked for from this far above the centre's feet, so a step up is walked onto.
    private const float GroundProbeRise = 2f;

    // Every positive actor id belongs to a range of the server; the crowd takes -1 to -8.
    private static int ActorId(int player) => -1 - player;

    private static readonly (string Set, string MainHand, string OffHand)[] Kits =
    [
        ("leather", "held.weapon.dagger", "held.shield.buckler"),
        ("iron", "held.weapon.mace", "held.shield.kite"),
        ("plate", "held.weapon.sword", "held.shield.kite"),
        ("sorcerer", "held.weapon.short-sword", "held.shield.tower"),
    ];

    private static readonly Lazy<string?[]> KitVisualKeys = new(() => Array.ConvertAll(Kits, VisualKeyOf));

    private readonly string[] _sessions = new string[MaxPlayers];
    private readonly string[] _names = new string[MaxPlayers];

    // Reused for every snapshot: the presenter reads it while it applies one and keeps no reference.
    private readonly List<ActorSnapshot> _actors = [];
    private Vector3 _centre;

    public int Count { get; private set; }

    // A crowd that starts from none walks around centre, under session ids no earlier crowd had, so the
    // presenter never slides a figure over from the old one. While it walks only its number changes.
    public void Show(int players, Vector3 centre)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(players);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(players, MaxPlayers);
        if (Count == 0 && players > 0)
        {
            _centre = centre;
            Guid crowd = Guid.NewGuid();
            for (int i = 0; i < MaxPlayers; i++)
            {
                _sessions[i] = $"capture-crowd-{crowd}-{i}";
                _names[i] = $"Crowd {i + 1}";
            }
        }

        Count = players;
    }

    public void Clear() => Count = 0;

    // The snapshot with the crowd behind its actors; without a crowd, the snapshot itself.
    public ServerSnapshotEnvelope AddTo(ServerSnapshotEnvelope snapshot, Map map)
    {
        if (Count == 0)
        {
            return snapshot;
        }

        _actors.Clear();
        _actors.AddRange(snapshot.Actors);

        // A function of the server tick alone, so lost or joined snapshots make no jump.
        double walked = snapshot.ServerTick * (double)PlayerSimulationTuning.DefaultWalkSpeed
            / (Radius * SimulationClock.AuthoritativeTicksPerSecond);
        for (int i = 0; i < Count; i++)
        {
            (double sin, double cos) = Math.SinCos((Math.Tau * i / MaxPlayers) + walked);
            Vector3 position = new(_centre.X + (Radius * (float)cos), _centre.Y, _centre.Z + (Radius * (float)sin));
            Vector3 probe = FxShadowRules.PlayerFeet(position) + (Vector3.UnitY * GroundProbeRise);
            if (FxGroundProbe.TryFindGroundY(map, probe, out float ground))
            {
                position.Y = ground + FxShadowRules.PlayerPoseToFeet;
            }

            _actors.Add(new ActorSnapshot(
                ActorId(i),
                CreatureKind.Player,
                _sessions[i],
                position,
                new Vector3(-(float)sin, 0f, (float)cos),
                CurrentHealth: 100,
                MaxHealth: 100,
                IsAlive: true,
                DisplayName: _names[i],
                VisualKey: KitVisualKeys.Value[i % Kits.Length]));
        }

        return snapshot with { Actors = _actors };
    }

    // The set's pieces, the first by id where it has two for a slot, with the kit's weapon and shield.
    private static string? VisualKeyOf((string Set, string MainHand, string OffHand) kit)
    {
        PlayerEquipmentVisuals visuals = new(kit.MainHand, kit.OffHand);
        foreach (EquipmentSet set in EquipmentCatalog.Shipped.Sets)
        {
            if (set.Id != kit.Set)
            {
                continue;
            }

            foreach (EquipmentItem item in set.Items.Span)
            {
                if (visuals.Get(item.Slot) is not null)
                {
                    continue;
                }

                visuals = PlayScene.WithWornVisual(visuals, item.Slot, item.VisualId);
            }
        }

        return PlayerEquipmentVisuals.Format(in visuals);
    }
}
