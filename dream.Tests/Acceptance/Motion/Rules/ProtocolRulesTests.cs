using System.Text;
using OpenTK.Mathematics;
using Xunit;
using Dream.Multiplayer.Protocol;
using Dream.Multiplayer.Sessions;
using Dream.Simulation.Combat;
using Dream.Simulation.Content;
using Dream.Simulation.Inventory;
using Dream.Simulation.Players;
using Dream.Simulation.Stats;
using Dream.Simulation.World;

namespace Dream.Tests.Acceptance.Motion.Rules;

/// <summary>
/// R003: the network protocol stays as it is. Each case is one message of join, movement, attack, cast or worn items,
/// compared as a whole encoded message with the bytes of commit <c>1fbfac0d</c>, but for what the new skills brought:
/// the version number 24, and the start tick of a cast event. A red case means a peer of protocol 24 and a peer of this
/// checkout no longer speak the same protocol.
/// </summary>
public sealed class ProtocolRulesTests
{
    private const string Session = "session-a";

    [AcceptanceFact("R003")]
    public void R003_TheProtocolVersionIsUnchanged() => Assert.Equal(24, TransportEnvelope.CurrentProtocolVersion);

    [AcceptanceTheory("R003")]
    [MemberData(nameof(Expected))]
    public void R003_AMessageIsEncodedAsBefore(string message, string expected) => Assert.Equal(expected, Messages()[message]());

    [AcceptanceFact("R003")]
    public void R003_EveryMessageHasItsExpectedBytes() =>
        Assert.Equal(Messages().Keys.Order(), Expected().Select(row => (string)row[0]).Order());

    public static IEnumerable<object[]> Expected() =>
        new (string Message, string Bytes)[]
        {
            ("join.client-hello", """{"protocolVersion":24,"messageKind":"client.hello","sequence":7,"payload":{"clientName":"client-a"}}"""),
            ("join.request", """{"protocolVersion":24,"messageKind":"client.join-request","sequence":7,"payload":{"requestedSessionId":"session-a","displayName":"Player A","accountToken":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa","holdSpawnProtection":true}}"""),
            ("join.server-hello", """{"protocolVersion":24,"messageKind":"server.hello","sequence":7,"payload":{"serverName":"server-a","protocolVersion":24,"currentServerTick":1234}}"""),
            ("join.accepted", """{"protocolVersion":24,"messageKind":"server.join-accepted","sequence":7,"payload":{"sessionId":"session-a","actorId":101,"currentServerTick":22,"roster":[{"sessionId":"session-a","actorId":101,"displayName":"Player A"}],"inventory":{"playerName":"Player A","columns":8,"rows":8,"bag":[[3,16,"gear.iron-blade",5,[4,0.25]]],"worn":[[100,5,"tool.torch",0,[]],[102,10,"gear.leather-cap",0,[]]],"gold":25},"initialActors":[{"actorId":101,"kind":0,"sessionId":"session-a","position":{"x":1.5,"y":2,"z":-3.25},"facing":{"x":-0,"y":-0,"z":-1},"currentHealth":90,"maxHealth":100,"isAlive":true,"interactionMode":1,"combatStats":{"strength":12,"attackSpeed":1.25,"vitality":11,"agility":10,"energy":9},"displayName":"Player A","progression":{"level":3,"experience":40,"experienceToNextLevel":250},"heldLight":1,"visualKey":"held.tool.blade|held.tool.torch|gear.leather-cap"}],"initialWorldMutationSequence":5,"worldTransferId":3,"worldClock":{"serverTick":22,"worldTicks":1000,"ticksPerDay":76800,"startOffsetTicks":19200},"world":{"id":1,"name":"Home","width":56,"height":16,"depth":56,"mapSource":"generated","generatorKey":"flat","generatorVersion":2},"terrain":{"chunks":4,"fragments":9,"bytes":4096,"sha256":"bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb"}}}"""),
            ("join.rejected", """{"protocolVersion":24,"messageKind":"server.join-rejected","sequence":7,"payload":{"reason":"server full"}}"""),
            ("movement.command", """{"protocolVersion":24,"messageKind":"player.command","sequence":7,"payload":{"commandFrame":{"sessionId":{"value":"session-a"},"sequence":12,"requestedMode":{"mode":1},"moveIntent":{"forwardAxis":1,"strafeAxis":-1,"verticalAxis":0.5,"jumpPressed":true,"freezePressed":true,"toggleNoclipPressed":true,"sprintHeld":true},"lookIntent":{"yawDelta":3,"pitchDelta":-2,"facing":{"x":1,"y":0,"z":0}},"primaryUsePressed":true}}}"""),
            ("movement.command-idle", """{"protocolVersion":24,"messageKind":"player.command","sequence":7,"payload":{"commandFrame":{"sessionId":{"value":"session-a"},"sequence":13,"requestedMode":{},"moveIntent":{"forwardAxis":0,"strafeAxis":0,"verticalAxis":0,"jumpPressed":false,"freezePressed":false,"toggleNoclipPressed":false,"sprintHeld":false},"lookIntent":{"yawDelta":0,"pitchDelta":0},"primaryUsePressed":false}}}"""),
            ("movement.snapshot-keyframe", """{"protocolVersion":24,"messageKind":"server.snapshot","sequence":7,"payload":{"snapshot":{"serverTick":100,"lastAcceptedCommandSequences":{"session-a":12},"actorFrame":{"seq":1,"actors":[[101,1023,0,"session-a","Player A",6144,8192,-13312,0,0,-4096,90,100,1,1,null,[12,1.25,11,10,9],[3,40,250],0,1,0,"held.tool.blade|held.tool.torch|gear.leather-cap"],[2000,767,1,null,null,16384,4096,16384,4096,0,0,40,40,1,null,null,null,null,0,3,"enemy.dire-wolf"]]},"interactionMode":1,"worldMutations":[],"damageEvents":[],"worldChecksumSequence":0}}}"""),
            ("movement.snapshot-delta", """{"protocolVersion":24,"messageKind":"server.snapshot","sequence":7,"payload":{"snapshot":{"serverTick":102,"lastAcceptedCommandSequences":{"session-a":12},"actorFrame":{"seq":2,"base":1,"actors":[[101,774,410,1024,-1024,4096,0,4096,0,0,"held.tool.blade|"],2000]},"interactionMode":1,"worldMutations":[],"damageEvents":[],"worldChecksumSequence":0}}}"""),
            ("movement.correction", """{"protocolVersion":24,"messageKind":"server.action","sequence":7,"payload":{"result":{"sessionId":"session-a","actionSequence":77,"serverTick":22,"accepted":false,"correction":{"correctedPosition":{"x":1,"y":2,"z":3},"correctedFacing":{"x":-0,"y":-0,"z":-1}}}}}"""),
            ("attack.intent", """{"protocolVersion":24,"messageKind":"player.action","sequence":7,"payload":{"sessionId":{"value":"session-a"},"actionSequence":77,"payload":{"$type":"combat.use","rayOrigin":{"x":1,"y":2,"z":3},"rayDirection":{"x":-0,"y":-0,"z":-1},"targetActorId":9}}}"""),
            ("attack.result", """{"protocolVersion":24,"messageKind":"server.action","sequence":7,"payload":{"result":{"sessionId":"session-a","actionSequence":77,"serverTick":22,"accepted":true,"payload":{"$type":"combat.resolution","targetActorId":2000,"targetKind":1,"damageApplied":12,"targetDied":false,"currentHealth":28,"maxHealth":40}}}}"""),
            ("attack.rejected", """{"protocolVersion":24,"messageKind":"server.action","sequence":7,"payload":{"result":{"sessionId":"session-a","actionSequence":77,"serverTick":22,"accepted":false,"rejection":{"reason":"Attack rejected.","detail":"cooldown"}}}}"""),
            ("attack.snapshot-damage", """{"protocolVersion":24,"messageKind":"server.snapshot","sequence":7,"payload":{"snapshot":{"serverTick":100,"lastAcceptedCommandSequences":{"session-a":12},"actors":[],"interactionMode":1,"worldMutations":[],"damageEvents":[{"actorId":2000,"kind":1,"amount":5,"actorDied":false,"currentHealth":35,"maxHealth":40},{"actorId":101,"kind":0,"amount":40,"actorDied":true,"currentHealth":0,"maxHealth":100,"hit":1}],"worldChecksumSequence":0}}}"""),
            ("cast.intent", """{"protocolVersion":24,"messageKind":"player.action","sequence":7,"payload":{"sessionId":{"value":"session-a"},"actionSequence":77,"payload":{"$type":"skill.use","skillKey":"skill.cleave"}}}"""),
            ("cast.intent-aimed", """{"protocolVersion":24,"messageKind":"player.action","sequence":7,"payload":{"sessionId":{"value":"session-a"},"actionSequence":77,"payload":{"$type":"skill.use","skillKey":"skill.bolt","aimDirection":{"x":0.6,"y":0,"z":0.8}}}}"""),
            ("cast.result", """{"protocolVersion":24,"messageKind":"server.action","sequence":7,"payload":{"result":{"sessionId":"session-a","actionSequence":77,"serverTick":22,"accepted":true,"payload":{"$type":"ability.used","key":"skill.mend","targetsHit":0,"damageApplied":0,"healthRestored":35}}}}"""),
            ("cast.snapshot-events", """{"protocolVersion":24,"messageKind":"server.snapshot","sequence":7,"payload":{"snapshot":{"serverTick":100,"lastAcceptedCommandSequences":{"session-a":12},"actors":[],"interactionMode":1,"worldMutations":[],"damageEvents":[],"worldChecksumSequence":0,"castEvents":[{"actorId":101,"kind":0,"origin":{"x":1.5,"y":2,"z":-3.25},"direction":{"x":-0,"y":-0,"z":-1},"range":3.5,"startTick":0},{"actorId":102,"kind":1,"origin":{"x":-10,"y":0.5,"z":4},"direction":{"x":0.6,"y":0,"z":0.8},"range":18,"startTick":0},{"actorId":103,"kind":2,"origin":{"x":0,"y":1,"z":0},"direction":{"x":0,"y":0,"z":0},"range":0,"startTick":0}]}}}"""),
            ("worn.equip", """{"protocolVersion":24,"messageKind":"player.action","sequence":7,"payload":{"sessionId":{"value":"session-a"},"actionSequence":77,"payload":{"$type":"inventory.equip","slotIndex":3}}}"""),
            ("worn.equip-slot", """{"protocolVersion":24,"messageKind":"player.action","sequence":7,"payload":{"sessionId":{"value":"session-a"},"actionSequence":77,"payload":{"$type":"inventory.equip","slotIndex":3,"targetSlotIndex":102}}}"""),
            ("worn.unequip", """{"protocolVersion":24,"messageKind":"player.action","sequence":7,"payload":{"sessionId":{"value":"session-a"},"actionSequence":77,"payload":{"$type":"inventory.unequip","slotIndex":102}}}"""),
            ("worn.unequip-cell", """{"protocolVersion":24,"messageKind":"player.action","sequence":7,"payload":{"sessionId":{"value":"session-a"},"actionSequence":77,"payload":{"$type":"inventory.unequip","slotIndex":102,"targetCell":17}}}"""),
            ("worn.move", """{"protocolVersion":24,"messageKind":"player.action","sequence":7,"payload":{"sessionId":{"value":"session-a"},"actionSequence":77,"payload":{"$type":"inventory.move","from":3,"to":11}}}"""),
            ("worn.result", """{"protocolVersion":24,"messageKind":"server.action","sequence":7,"payload":{"result":{"sessionId":"session-a","actionSequence":77,"serverTick":22,"accepted":true,"payload":{"$type":"inventory.changed","inventory":{"playerName":"Player A","columns":8,"rows":8,"bag":[[3,16,"gear.iron-blade",5,[4,0.25]]],"worn":[[100,5,"tool.torch",0,[]],[102,10,"gear.leather-cap",0,[]]],"gold":25}}}}}"""),
            ("worn.push", """{"protocolVersion":24,"messageKind":"server.inventory-push","sequence":7,"payload":{"inventory":{"playerName":"Player A","columns":8,"rows":8,"bag":[[3,16,"gear.iron-blade",5,[4,0.25]]],"worn":[[100,5,"tool.torch",0,[]],[102,10,"gear.leather-cap",0,[]]],"gold":25},"notices":[{"itemDisplayName":"Iron Blade","rarity":1,"lost":false,"gone":false}]}}"""),
        }.Select(row => new object[] { row.Message, row.Bytes });

    internal static Dictionary<string, Func<string>> Messages()
    {
        PlayerSessionId session = new(Session);
        PlayerInventorySnapshot inventory = Inventory();
        return new Dictionary<string, Func<string>>
        {
            ["join.client-hello"] = Case(new ClientHelloMessage("client-a")),
            ["join.request"] = Case(new ClientJoinRequestMessage(Session, "Player A", new string('a', 43), HoldSpawnProtection: true)),
            ["join.server-hello"] = Case(new ServerHelloMessage("server-a", 24, 1234)),
            ["join.accepted"] = Case(new JoinAcceptedMessage(
                Session,
                101,
                22,
                InitialWorld: null,
                Roster: [new PlayerRosterEntry(Session, 101, "Player A")],
                Inventory: inventory,
                InitialActors: [Player(new Vector3(1.5f, 2f, -3.25f))],
                InitialWorldMutationSequence: 5,
                WorldTransferId: 3,
                WorldClock: new WorldClockAnchor(22, 1000, 76800, 19200),
                World: new WorldDescriptorWire(1, "Home", 56, 16, 56, "generated", "flat", 2),
                Terrain: new TerrainTransferManifest(4, 9, 4096, new string('b', 64)))),
            ["join.rejected"] = Case(new JoinRejectedMessage("server full")),

            ["movement.command"] = Case(new PlayerCommandMessage(new PlayerCommandFrame(
                session,
                12,
                new PlayerModeSwitchIntent(PlayerInteractionMode.Combat),
                new PlayerMoveIntent(1f, -1f, 0.5f, JumpPressed: true, FreezePressed: true, ToggleNoclipPressed: true, SprintHeld: true),
                new PlayerLookIntent(3f, -2f, Vector3.UnitX),
                PrimaryUsePressed: true))),
            ["movement.command-idle"] = Case(new PlayerCommandMessage(PlayerCommandFrame.CreateIdle(session, 13))),
            ["movement.snapshot-keyframe"] = () => Snapshots().Keyframe,
            ["movement.snapshot-delta"] = () => Snapshots().Delta,
            ["movement.correction"] = Case(new ServerActionMessage(new AuthoritativeActionResult(
                Session, 77, 22, Accepted: false, Payload: null,
                Correction: new ClientCorrectionDelta(new Vector3(1f, 2f, 3f), -Vector3.UnitZ)))),

            ["attack.intent"] = Case(Action(new CombatUseIntent(new Vector3(1f, 2f, 3f), -Vector3.UnitZ, 9))),
            ["attack.result"] = Case(Result(new CombatResolutionResult(2000, CreatureKind.Enemy, 12, false, 28, 40))),
            ["attack.rejected"] = Case(new ServerActionMessage(new AuthoritativeActionResult(
                Session, 77, 22, Accepted: false, Payload: null,
                Rejection: new RejectedUseDelta("Attack rejected.", "cooldown")))),
            ["attack.snapshot-damage"] = Case(new ServerSnapshotMessage(Envelope(
                damage:
                [
                    new DamageEventDelta(2000, CreatureKind.Enemy, 5, false, 35, 40),
                    new DamageEventDelta(101, CreatureKind.Player, 40, true, 0, 100, FloatingCombatTextKind.Critical),
                ]))),

            ["cast.intent"] = Case(Action(new SkillUseIntent("skill.cleave"))),
            ["cast.intent-aimed"] = Case(Action(new SkillUseIntent("skill.bolt", new Vector3(0.6f, 0f, 0.8f)))),
            ["cast.result"] = Case(Result(new AbilityUsedResult("skill.mend", 0, 0, 35))),
            ["cast.snapshot-events"] = Case(new ServerSnapshotMessage(Envelope(
                casts:
                [
                    new CastEventDelta(101, SkillKind.MeleeArc, new Vector3(1.5f, 2f, -3.25f), -Vector3.UnitZ, 3.5f),
                    new CastEventDelta(102, SkillKind.RangedBolt, new Vector3(-10f, 0.5f, 4f), new Vector3(0.6f, 0f, 0.8f), 18f),
                    new CastEventDelta(103, SkillKind.SelfHeal, Vector3.UnitY, Vector3.Zero, 0f),
                ]))),

            ["worn.equip"] = Case(Action(new InventoryEquipIntent(3))),
            ["worn.equip-slot"] = Case(Action(new InventoryEquipIntent(3, 102))),
            ["worn.unequip"] = Case(Action(new InventoryUnequipIntent(102))),
            ["worn.unequip-cell"] = Case(Action(new InventoryUnequipIntent(102, 17))),
            ["worn.move"] = Case(Action(new InventoryMoveIntent(3, 11))),
            ["worn.result"] = Case(Result(new InventoryChangedResult(inventory))),
            ["worn.push"] = Case(new InventoryPushMessage(inventory, [new LootNotice("Iron Blade", ItemRarity.Uncommon, Lost: false)])),
        };
    }

    private static Func<string> Case<T>(T message)
        where T : IProtocolMessage =>
        () => Encoding.UTF8.GetString(new TransportJsonCodec().Encode(
            new TransportEnvelope(TransportEnvelope.CurrentProtocolVersion, message.MessageKind, 7), message));

    private static PlayerActionMessage Action(IPlayerActionPayload payload) => new(new PlayerSessionId(Session), 77, payload);

    private static ServerActionMessage Result(IActionResultPayload payload) =>
        new(new AuthoritativeActionResult(Session, 77, 22, Accepted: true, Payload: payload));

    // A keyframe and the delta after it, as the server sends actors: the player moves, turns and changes what is worn.
    private static (string Keyframe, string Delta) Snapshots()
    {
        ActorDeltaChain chain = new();
        ActorSnapshot[] first = [Player(new Vector3(1.5f, 2f, -3.25f)), Wolf(new Vector3(4f, 1f, 4f))];
        ActorSnapshot[] second =
        [
            Player(new Vector3(1.6f, 2.25f, -3.5f)) with
            {
                Facing = Vector3.UnitX,
                HeldLight = HeldLightKind.None,
                VisualKey = "held.tool.blade|",
            },
            first[1],
        ];
        string keyframe = Case(new ServerSnapshotMessage(Envelope(100, first) with { ActorDelta = chain.Next(100, first) }))();
        string delta = Case(new ServerSnapshotMessage(Envelope(102, second) with { ActorDelta = chain.Next(102, second) }))();
        return (keyframe, delta);
    }

    private static ServerSnapshotEnvelope Envelope(
        ulong tick = 100,
        ActorSnapshot[]? actors = null,
        DamageEventDelta[]? damage = null,
        CastEventDelta[]? casts = null) =>
        new(
            tick,
            new Dictionary<string, ulong> { [Session] = 12 },
            actors ?? [],
            PlayerInteractionMode.Combat,
            null,
            [],
            damage ?? [],
            null,
            0,
            casts);

    private static ActorSnapshot Player(Vector3 position) =>
        new(
            101,
            CreatureKind.Player,
            Session,
            position,
            -Vector3.UnitZ,
            90,
            100,
            true,
            PlayerInteractionMode.Combat,
            new PlayerCombatStatsSnapshot(12, 1.25f, 11, 10, 9),
            "Player A",
            new PlayerProgressionSnapshot(3, 40, 250),
            HeldLight: HeldLightKind.Torch,
            VisualKey: "held.tool.blade|held.tool.torch|gear.leather-cap");

    private static ActorSnapshot Wolf(Vector3 position) =>
        new(2000, CreatureKind.Enemy, null, position, Vector3.UnitX, 40, 40, true, EnemyLevel: 3, VisualKey: "enemy.dire-wolf");

    private static PlayerInventorySnapshot Inventory() =>
        new(
            "Player A",
            8,
            8,
            [new InventorySlotSnapshot(3, Item("gear.iron-blade", 16, ItemRarity.Uncommon, [new StatModifier(StatId.AttackSpeed, StatOp.Flat, 0.25f)]))],
            EquippedSlot: new InventorySlotSnapshot(100, Item("tool.torch", 5), IsEquipped: true),
            Equipment: [new InventorySlotSnapshot(102, Item("gear.leather-cap", 10), IsEquipped: true)],
            Gold: 25);

    private static InventoryItemSnapshot Item(string kind, long id, ItemRarity rarity = ItemRarity.Common, StatModifier[]? rolled = null)
    {
        Assert.True(ContentCatalog.Shipped.TryGetItem(kind, out ItemDefinition? item), kind);
        IReadOnlyList<StatModifier> modifiers = rolled ?? [.. item.Modifiers];
        return new InventoryItemSnapshot(
            id,
            item.Key,
            item.DisplayName,
            item.VisualId,
            1,
            item.Description,
            item.DetailLines,
            modifiers.Count == 0 ? null : modifiers,
            item.HeldLight,
            item.EquipSlotMask,
            rarity,
            rolled != null);
    }
}
