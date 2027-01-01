using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Dream.Multiplayer.Protocol;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Pins;

public sealed class R133_ProtocolBytesAreUnchangedTests
{
    // The base 7257adee had 23; 24 came with the new skills, not with the world's look.
    private const int Version = 24;

    // One message of each kind, and one of each action and result that a message can carry, as the codec of the
    // base 7257adee wrote them. The values are made up; the bytes are the base's but for the version number.
    private static readonly string[] AtTheBase =
    [
        """
        {"protocolVersion":24,"messageKind":"client.character-list","sequence":7,"payload":{"accountToken":"s2"}}
        """,
        """
        {"protocolVersion":24,"messageKind":"client.chat","sequence":7,"payload":{"channel":1,"text":"s3","target":"s4"}}
        """,
        """
        {"protocolVersion":24,"messageKind":"client.hello","sequence":7,"payload":{"clientName":"s2"}}
        """,
        """
        {"protocolVersion":24,"messageKind":"client.join-request","sequence":7,"payload":{"requestedSessionId":"s2","displayName":"s3","accountToken":"s4","holdSpawnProtection":true}}
        """,
        """
        {"protocolVersion":24,"messageKind":"client.world-resync","sequence":7,"payload":{"clientChecksum":3}}
        """,
        """
        {"protocolVersion":24,"messageKind":"server.inventory-push","sequence":7,"payload":{"inventory":{"playerName":"s3","columns":5,"rows":1,"bag":[[4,1,"s2",13,[],5,"s3","s4"]],"worn":[[100,2,"s5",13,[],1,"s6","s7"],[101,4,"s0",13,[],3,"s1","s2"]],"gold":2,"quick":[[5,1,"s4"]]},"notices":[{"itemDisplayName":"s7","rarity":1,"lost":true,"gone":true}]}}
        """,
        """
        {"protocolVersion":24,"messageKind":"server.join-accepted","sequence":7,"payload":{"sessionId":"s2","actorId":4,"currentServerTick":5,"initialWorld":{"w":2,"h":3,"d":4,"seq":5,"p":[1,2,3,14,1],"s":[1,2,3],"r":[1,2,3,3,1,2048,2048,2048,16384]},"roster":[{"sessionId":"s5","actorId":4,"displayName":"s7"}],"inventory":{"playerName":"s0","columns":3,"rows":4,"bag":[[2,4,"s8",13,[],3,"s0","s1"]],"worn":[[100,5,"s2",13,[],4,"s3","s4"],[101,2,"s6",13,[],1,"s7","s8"]],"gold":5,"quick":[[3,1,"s1"]]},"initialActors":[{"actorId":3,"kind":1,"sessionId":"s6","position":{"x":1.5,"y":2.5,"z":3.5},"facing":{"x":1.5,"y":2.5,"z":3.5},"currentHealth":3,"maxHealth":4,"isAlive":true,"interactionMode":1,"combatStats":{"strength":3,"attackSpeed":4,"vitality":5,"agility":1,"energy":2},"displayName":"s1","progression":{"level":5,"experience":1,"experienceToNextLevel":2},"enemyBehaviorState":1,"starvedTicks":4,"heldLight":1,"enemyLevel":2,"visualKey":"s2"}],"initialWorldMutationSequence":4,"worldTransferId":5,"worldClock":{"serverTick":2,"worldTicks":3,"ticksPerDay":4,"startOffsetTicks":5},"world":{"id":2,"name":"s3","width":4,"height":5,"depth":1,"mapSource":"s7","generatorKey":"s8","generatorVersion":4},"terrain":{"chunks":1,"fragments":2,"bytes":3,"sha256":"s5"}}}
        """,
        """
        {"protocolVersion":24,"messageKind":"server.join-rejected","sequence":7,"payload":{"reason":"s2"}}
        """,
        """
        {"protocolVersion":24,"messageKind":"player.action","sequence":7,"payload":{"sessionId":{"value":"s3"},"actionSequence":5,"payload":{"$type":"build.use","placementTarget":{"x":1.5,"y":2.5,"z":3.5}}}}
        """,
        """
        {"protocolVersion":24,"messageKind":"player.action","sequence":7,"payload":{"sessionId":{"value":"s3"},"actionSequence":5,"payload":{"$type":"build.material","materialId":1}}}
        """,
        """
        {"protocolVersion":24,"messageKind":"player.action","sequence":7,"payload":{"sessionId":{"value":"s3"},"actionSequence":5,"payload":{"$type":"combat.use","rayOrigin":{"x":1.5,"y":2.5,"z":3.5},"rayDirection":{"x":1.5,"y":2.5,"z":3.5},"targetActorId":5}}}
        """,
        """
        {"protocolVersion":24,"messageKind":"player.action","sequence":7,"payload":{"sessionId":{"value":"s3"},"actionSequence":5,"payload":{"$type":"inventory.equip","slotIndex":3,"targetSlotIndex":4}}}
        """,
        """
        {"protocolVersion":24,"messageKind":"player.action","sequence":7,"payload":{"sessionId":{"value":"s3"},"actionSequence":5,"payload":{"$type":"inventory.unequip","slotIndex":3,"targetCell":4}}}
        """,
        """
        {"protocolVersion":24,"messageKind":"player.action","sequence":7,"payload":{"sessionId":{"value":"s3"},"actionSequence":5,"payload":{"$type":"inventory.move","from":3,"to":4}}}
        """,
        """
        {"protocolVersion":24,"messageKind":"player.action","sequence":7,"payload":{"sessionId":{"value":"s3"},"actionSequence":5,"payload":{"$type":"inventory.destroy","slotIndex":3,"itemInstanceId":4}}}
        """,
        """
        {"protocolVersion":24,"messageKind":"player.action","sequence":7,"payload":{"sessionId":{"value":"s3"},"actionSequence":5,"payload":{"$type":"inventory.drop","slotIndex":3,"itemInstanceId":4}}}
        """,
        """
        {"protocolVersion":24,"messageKind":"player.action","sequence":7,"payload":{"sessionId":{"value":"s3"},"actionSequence":5,"payload":{"$type":"player.stats.update","stats":{"strength":4,"attackSpeed":5,"vitality":1,"agility":2,"energy":3}}}}
        """,
        """
        {"protocolVersion":24,"messageKind":"player.action","sequence":7,"payload":{"sessionId":{"value":"s3"},"actionSequence":5,"payload":{"$type":"player.stats.spend","stat":1,"points":4}}}
        """,
        """
        {"protocolVersion":24,"messageKind":"player.action","sequence":7,"payload":{"sessionId":{"value":"s3"},"actionSequence":5,"payload":{"$type":"ground.pickup","itemInstanceId":3}}}
        """,
        """
        {"protocolVersion":24,"messageKind":"player.action","sequence":7,"payload":{"sessionId":{"value":"s3"},"actionSequence":5,"payload":{"$type":"npc.interact","npcActorId":3}}}
        """,
        """
        {"protocolVersion":24,"messageKind":"player.action","sequence":7,"payload":{"sessionId":{"value":"s3"},"actionSequence":5,"payload":{"$type":"vendor.buy","npcActorId":3,"itemKind":"s8"}}}
        """,
        """
        {"protocolVersion":24,"messageKind":"player.action","sequence":7,"payload":{"sessionId":{"value":"s3"},"actionSequence":5,"payload":{"$type":"vendor.sell","npcActorId":3,"slotIndex":4,"itemInstanceId":5}}}
        """,
        """
        {"protocolVersion":24,"messageKind":"player.action","sequence":7,"payload":{"sessionId":{"value":"s3"},"actionSequence":5,"payload":{"$type":"skill.use","skillKey":"s7","aimDirection":{"x":1.5,"y":2.5,"z":3.5}}}}
        """,
        """
        {"protocolVersion":24,"messageKind":"player.action","sequence":7,"payload":{"sessionId":{"value":"s3"},"actionSequence":5,"payload":{"$type":"item.use","slotIndex":3,"itemInstanceId":4}}}
        """,
        """
        {"protocolVersion":24,"messageKind":"player.action","sequence":7,"payload":{"sessionId":{"value":"s3"},"actionSequence":5,"payload":{"$type":"quickbar.bind","slot":3,"kind":1,"key":"s0"}}}
        """,
        """
        {"protocolVersion":24,"messageKind":"player.action","sequence":7,"payload":{"sessionId":{"value":"s3"},"actionSequence":5,"payload":{"$type":"party.invite","targetName":"s7"}}}
        """,
        """
        {"protocolVersion":24,"messageKind":"player.action","sequence":7,"payload":{"sessionId":{"value":"s3"},"actionSequence":5,"payload":{"$type":"party.respond","accept":true}}}
        """,
        """
        {"protocolVersion":24,"messageKind":"player.action","sequence":7,"payload":{"sessionId":{"value":"s3"},"actionSequence":5,"payload":{"$type":"party.leave"}}}
        """,
        """
        {"protocolVersion":24,"messageKind":"player.action","sequence":7,"payload":{"sessionId":{"value":"s3"},"actionSequence":5,"payload":{"$type":"trade.request","targetName":"s7"}}}
        """,
        """
        {"protocolVersion":24,"messageKind":"player.action","sequence":7,"payload":{"sessionId":{"value":"s3"},"actionSequence":5,"payload":{"$type":"trade.respond","accept":true}}}
        """,
        """
        {"protocolVersion":24,"messageKind":"player.action","sequence":7,"payload":{"sessionId":{"value":"s3"},"actionSequence":5,"payload":{"$type":"trade.offer","itemInstanceIds":[4],"gold":5}}}
        """,
        """
        {"protocolVersion":24,"messageKind":"player.action","sequence":7,"payload":{"sessionId":{"value":"s3"},"actionSequence":5,"payload":{"$type":"trade.lock"}}}
        """,
        """
        {"protocolVersion":24,"messageKind":"player.action","sequence":7,"payload":{"sessionId":{"value":"s3"},"actionSequence":5,"payload":{"$type":"trade.confirm"}}}
        """,
        """
        {"protocolVersion":24,"messageKind":"player.action","sequence":7,"payload":{"sessionId":{"value":"s3"},"actionSequence":5,"payload":{"$type":"trade.cancel"}}}
        """,
        """
        {"protocolVersion":24,"messageKind":"player.action","sequence":7,"payload":{"sessionId":{"value":"s3"},"actionSequence":5,"payload":{"$type":"quest.accept","npcActorId":3,"questKey":"s8"}}}
        """,
        """
        {"protocolVersion":24,"messageKind":"player.action","sequence":7,"payload":{"sessionId":{"value":"s3"},"actionSequence":5,"payload":{"$type":"quest.turn-in","npcActorId":3,"questKey":"s8"}}}
        """,
        """
        {"protocolVersion":24,"messageKind":"player.action","sequence":7,"payload":{"sessionId":{"value":"s3"},"actionSequence":5,"payload":{"$type":"quest.abandon","questKey":"s7"}}}
        """,
        """
        {"protocolVersion":24,"messageKind":"player.command","sequence":7,"payload":{"commandFrame":{"sessionId":{"value":"s4"},"sequence":1,"requestedMode":{"mode":1},"moveIntent":{"forwardAxis":5,"strafeAxis":1,"verticalAxis":2,"jumpPressed":true,"freezePressed":true,"toggleNoclipPressed":true,"sprintHeld":true},"lookIntent":{"yawDelta":3,"pitchDelta":4,"facing":{"x":1.5,"y":2.5,"z":3.5}},"primaryUsePressed":true}}}
        """,
        """
        {"protocolVersion":24,"messageKind":"server.action","sequence":7,"payload":{"result":{"sessionId":"s3","actionSequence":5,"serverTick":1,"accepted":true,"payload":{"$type":"world.mutation","kind":1,"cellPosition":{"x":1.5,"y":2.5,"z":3.5},"applied":true},"correction":{"correctedPosition":{"x":1.5,"y":2.5,"z":3.5},"correctedFacing":{"x":1.5,"y":2.5,"z":3.5}},"rejection":{"reason":"s7","detail":"s8"}}}}
        """,
        """
        {"protocolVersion":24,"messageKind":"server.action","sequence":7,"payload":{"result":{"sessionId":"s3","actionSequence":5,"serverTick":1,"accepted":true,"payload":{"$type":"combat.resolution","targetActorId":5,"targetKind":1,"damageApplied":2,"targetDied":true,"currentHealth":4,"maxHealth":5},"correction":{"correctedPosition":{"x":1.5,"y":2.5,"z":3.5},"correctedFacing":{"x":1.5,"y":2.5,"z":3.5}},"rejection":{"reason":"s1","detail":"s2"}}}}
        """,
        """
        {"protocolVersion":24,"messageKind":"server.action","sequence":7,"payload":{"result":{"sessionId":"s3","actionSequence":5,"serverTick":1,"accepted":true,"payload":{"$type":"inventory.changed","inventory":{"playerName":"s1","columns":2,"rows":3,"bag":[],"worn":[[100,2,"s4",13,[],1,"s5","s6"]],"gold":5,"quick":[[3,1,"s8"]]}},"correction":{"correctedPosition":{"x":1.5,"y":2.5,"z":3.5},"correctedFacing":{"x":1.5,"y":2.5,"z":3.5}},"rejection":{"reason":"s4","detail":"s5"}}}}
        """,
        """
        {"protocolVersion":24,"messageKind":"server.action","sequence":7,"payload":{"result":{"sessionId":"s3","actionSequence":5,"serverTick":1,"accepted":true,"payload":{"$type":"player.stats.update","stats":{"strength":1,"attackSpeed":2,"vitality":3,"agility":4,"energy":5}},"correction":{"correctedPosition":{"x":1.5,"y":2.5,"z":3.5},"correctedFacing":{"x":1.5,"y":2.5,"z":3.5}},"rejection":{"reason":"s1","detail":"s2"}}}}
        """,
        """
        {"protocolVersion":24,"messageKind":"server.action","sequence":7,"payload":{"result":{"sessionId":"s3","actionSequence":5,"serverTick":1,"accepted":true,"payload":{"$type":"vendor.opened","npcActorId":5,"displayName":"s1","stock":[{"itemKind":"s4","price":5}]},"correction":{"correctedPosition":{"x":1.5,"y":2.5,"z":3.5},"correctedFacing":{"x":1.5,"y":2.5,"z":3.5}},"rejection":{"reason":"s1","detail":"s2"}}}}
        """,
        """
        {"protocolVersion":24,"messageKind":"server.action","sequence":7,"payload":{"result":{"sessionId":"s3","actionSequence":5,"serverTick":1,"accepted":true,"payload":{"$type":"ability.used","key":"s0","targetsHit":1,"damageApplied":2,"healthRestored":3},"correction":{"correctedPosition":{"x":1.5,"y":2.5,"z":3.5},"correctedFacing":{"x":1.5,"y":2.5,"z":3.5}},"rejection":{"reason":"s8","detail":"s0"}}}}
        """,
        """
        {"protocolVersion":24,"messageKind":"server.action","sequence":7,"payload":{"result":{"sessionId":"s3","actionSequence":5,"serverTick":1,"accepted":true,"payload":{"$type":"npc.dialogue","npcActorId":5,"npcName":"s1","greeting":"s2","quests":[{"key":"s5","title":"s6","description":"s7","rewardText":"s8","state":1}]},"correction":{"correctedPosition":{"x":1.5,"y":2.5,"z":3.5},"correctedFacing":{"x":1.5,"y":2.5,"z":3.5}},"rejection":{"reason":"s5","detail":"s6"}}}}
        """,
        """
        {"protocolVersion":24,"messageKind":"server.character-list","sequence":7,"payload":{"characters":[{"displayName":"s4","level":1}]}}
        """,
        """
        {"protocolVersion":24,"messageKind":"server.chat","sequence":7,"payload":{"channel":1,"from":"s3","text":"s4","serverTick":1}}
        """,
        """
        {"protocolVersion":24,"messageKind":"server.ground-items","sequence":7,"payload":{"reset":true,"upserts":[{"itemInstanceId":1,"itemKind":"s6","rarity":1,"position":{"x":1.5,"y":2.5,"z":3.5},"claimantActorId":5,"claimExpiresTick":1}],"removedIds":[3]}}
        """,
        """
        {"protocolVersion":24,"messageKind":"server.hello","sequence":7,"payload":{"serverName":"s2","protocolVersion":4,"currentServerTick":5}}
        """,
        """
        {"protocolVersion":24,"messageKind":"server.party","sequence":7,"payload":{"members":[{"name":"s4","level":1,"currentHealth":2,"maxHealth":3,"isLeader":true}],"pendingInviteFrom":"s0"}}
        """,
        """
        {"protocolVersion":24,"messageKind":"server.progress","sequence":7,"payload":{"level":3,"experience":4,"experienceToNextLevel":5,"baseStats":{"strength":2,"attackSpeed":3,"vitality":4,"agility":5,"energy":1}}}
        """,
        """
        {"protocolVersion":24,"messageKind":"server.vitals","sequence":7,"payload":{"currentMana":3,"maxMana":4,"cooldowns":[{"key":"s6","readyTick":3}]}}
        """,
        """
        {"protocolVersion":24,"messageKind":"server.quest-log","sequence":7,"payload":{"entries":[{"key":"s4","title":"s5","state":2,"objectives":[{"text":"s0","have":1,"need":2}]}]}}
        """,
        """
        {"protocolVersion":24,"messageKind":"server.snapshot","sequence":7,"payload":{"snapshot":{"serverTick":482031711295365459,"lastAcceptedCommandSequences":{"-5":18446744073709551615,"\u002Bplus/slash?query=1\u0026x=\u003Cy\u003E":3092986065322827082,"xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx":4409192699726534611,"-3":18446744073709551615,"player-1656501810":18446744073709551615},"actors":[{"actorId":-753,"kind":0,"position":{"x":4592.4517,"y":3.3068102E-07,"z":100},"facing":{"x":41.405643,"y":1.9631843E-06,"z":-1621.3188},"currentHealth":-2147483648,"maxHealth":-2147483648,"isAlive":true,"displayName":"xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx","progression":{"level":-952,"experience":146,"experienceToNextLevel":586},"enemyBehaviorState":4}],"interactionMode":-1,"world":{"w":28,"h":4,"d":56,"p":[-1,0,0,2402711527,2,-950,-2048,-2048],"r":[0,1000,0,5,2,2048,153,0,2468,2416,0,0,205]},"damageEvents":[{"actorId":33,"kind":2,"amount":138,"actorDied":false,"currentHealth":-19,"maxHealth":-2147483648},{"actorId":868,"kind":1,"amount":903,"actorDied":true,"currentHealth":288,"maxHealth":408},{"actorId":488,"kind":-1,"amount":724,"actorDied":false,"currentHealth":844,"maxHealth":712},{"actorId":703,"kind":-1,"amount":100,"actorDied":false,"currentHealth":-2147483648,"maxHealth":-772}],"worldChecksum":4115330814623395425,"worldChecksumSequence":2710731350468090148},"worldTransferId":4}}
        """,
        """
        {"protocolVersion":24,"messageKind":"server.trade","sequence":7,"payload":{"stage":1,"partner":"s3","myItems":[{"itemInstanceId":2,"itemKind":"s7","rarity":1,"summary":"s0"}],"myGold":1,"myLocked":true,"myConfirmed":true,"theirItems":[{"itemInstanceId":1,"itemKind":"s7","rarity":1,"summary":"s0"}],"theirGold":5,"theirLocked":true,"theirConfirmed":true,"endReason":"s4"}}
        """,
        """
        {"protocolVersion":24,"messageKind":"server.world-clock","sequence":7,"payload":{"anchor":{"serverTick":4,"worldTicks":5,"ticksPerDay":1,"startOffsetTicks":2}}}
        """,
        """
        {"protocolVersion":24,"messageKind":"server.terrain-chunk","sequence":7,"payload":{"transferId":3,"index":4,"chunks":[{"x":3,"z":4,"v":5,"n":1,"data":"Aw=="}],"final":true}}
        """,
        """
        {"protocolVersion":24,"messageKind":"server.world-chunk","sequence":7,"payload":{"transferId":3,"chunkIndex":4,"world":{"w":2,"h":3,"d":4,"seq":5,"p":[1,2,3,14,1],"s":[1,2,3],"r":[1,2,3,3,1,2048,2048,2048,16384]},"final":true}}
        """
    ];

    [WorldLookFact("R133")]
    public void EveryMessageOfTheBaseIsReadAndWrittenBackByteForByte()
    {
        List<string> faults = [.. AtTheBase.Select(message => Fault(message)).OfType<string>()];

        Assert.True(TransportEnvelope.CurrentProtocolVersion == Version, $"R133: looked for protocol version {Version}, measured {TransportEnvelope.CurrentProtocolVersion}");
        Assert.True(faults.Count == 0, $"R133: looked for the bytes of the base, {faults.Count} of {AtTheBase.Length} messages differ: {string.Join(" | ", faults.Take(3))}");
    }

    [WorldLookFact("R133")]
    public void TheCodecKnowsTheSameKindsActionsAndResultsAsTheBase()
    {
        List<JsonElement> pinned = [.. AtTheBase.Select(message => JsonDocument.Parse(message).RootElement)];
        string Join(IEnumerable<string> names) => string.Join(" ", names.Distinct().Order(StringComparer.Ordinal));
        string Carried(string kind, params string[] path) => Join(pinned
            .Where(m => m.GetProperty("messageKind").GetString() == kind)
            .Select(m => path.Aggregate(m, (element, name) => element.GetProperty(name)).GetProperty("$type").GetString()!));
        string Offered(Type payload) => Join(payload.GetCustomAttributes<JsonDerivedTypeAttribute>().Select(a => (string)a.TypeDiscriminator!));

        object? known = typeof(TransportJsonCodec).GetField("KnownMessageKinds", BindingFlags.Static | BindingFlags.NonPublic)?.GetValue(null);
        Assert.True(known is IEnumerable<string>, "R133: looked for the codec's list of message kinds, found none");
        Same("message kinds", Join(pinned.Select(m => m.GetProperty("messageKind").GetString()!)), Join((IEnumerable<string>)known!));
        Same("player actions", Carried("player.action", "payload", "payload"), Offered(typeof(IPlayerActionPayload)));
        Same("action results", Carried("server.action", "payload", "result", "payload"), Offered(typeof(IActionResultPayload)));
    }

    // The same comparison refuses a message with one byte changed, and one with a field the codec does not write.
    [WorldLookFact("R133")]
    public void TheMeasureRefusesOneChangedByte()
    {
        string message = AtTheBase.First(m => m.Contains("\"sequence\":7", StringComparison.Ordinal));

        Assert.Null(Fault(message));
        Assert.NotNull(Fault(message.Replace("\"sequence\":7", "\"sequence\":07", StringComparison.Ordinal)));
        Assert.NotNull(Fault(message.Replace("\"sequence\":7", "\"sequence\":7,\"extra\":1", StringComparison.Ordinal)));
    }

    // Null when the codec reads the message and writes exactly these bytes again.
    private static string? Fault(string message)
    {
        string kind = Kind(message);
        try
        {
            TransportJsonCodec codec = new();
            DecodedProtocolMessage decoded = codec.Decode(Encoding.UTF8.GetBytes(message));
            MethodInfo encode = typeof(TransportJsonCodec).GetMethods()
                .Single(m => m.Name == "Encode" && m.GetParameters().Length == 2)
                .MakeGenericMethod(decoded.Message.GetType());
            byte[] written = (byte[])encode.Invoke(codec, [decoded.Envelope, decoded.Message])!;
            byte[] wanted = Encoding.UTF8.GetBytes(message);
            if (written.AsSpan().SequenceEqual(wanted))
            {
                return null;
            }

            int at = written.AsSpan().CommonPrefixLength(wanted);
            string Around(byte[] bytes) => Encoding.UTF8.GetString(bytes, Math.Max(0, at - 30), Math.Min(60, bytes.Length - Math.Max(0, at - 30)));
            return $"{kind} differs at byte {at}: wanted ...{Around(wanted)}..., measured ...{Around(written)}...";
        }
        catch (Exception error)
        {
            return $"{kind} is not read: {(error.InnerException ?? error).Message}";
        }
    }

    private static string Kind(string message) =>
        Regex.Match(message, "\"messageKind\":\"([^\"]*)\"").Groups[1].Value;

    private static void Same(string what, string pinned, string measured) =>
        Assert.True(pinned == measured, $"R133: looked for the {what} of the base ({pinned}), measured ({measured})");
}
