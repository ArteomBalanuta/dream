using System.Reflection;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Dream.Multiplayer.Protocol;
using Dream.Multiplayer.Sessions;
using Dream.Simulation.World;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Covered;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

public sealed class R071_WireFormatHasTestsTests
{
    private const string Id = "R071";

    // What a test of the wire format does.
    private const string Wire = @"\bTransportJsonCodec\b|\bCodec\.(Encode|Decode)|Loopback";

    // The fields of the messages that casts travel in, as they are at the base.
    private static readonly (Type Message, string[] Fields)[] BaseFields =
    [
        (typeof(SkillUseIntent), ["SkillKey", "AimDirection"]),
        (typeof(CastEventDelta), ["ActorId", "Kind", "Origin", "Direction", "Range"]),
        (typeof(ServerSnapshotEnvelope),
        [
            "ServerTick", "LastAcceptedCommandSequences", "Actors", "InteractionMode", "World", "WorldMutations",
            "DamageEvents", "WorldChecksum", "WorldChecksumSequence", "CastEvents"
        ]),
        (typeof(JoinAcceptedMessage),
        [
            "SessionId", "ActorId", "CurrentServerTick", "InitialWorld", "Roster", "Inventory", "InitialActors",
            "InitialWorldMutationSequence", "WorldTransferId", "WorldClock", "World", "Terrain"
        ])
    ];

    // Every message, action and result of the protocol at the base.
    private static readonly string[] BaseMessages =
    [
        "AbilityUsedResult", "BuildMaterialSelectIntent", "BuildUseIntent", "ClientCharacterListRequest",
        "ClientChatMessage", "ClientHelloMessage", "ClientJoinRequestMessage", "ClientWorldResyncRequestMessage",
        "CombatResolutionResult", "CombatUseIntent", "GroundPickupIntent", "InventoryChangedResult",
        "InventoryDestroyIntent", "InventoryDropIntent", "InventoryEquipIntent", "InventoryMoveIntent",
        "InventoryPushMessage", "InventoryUnequipIntent", "ItemUseIntent", "JoinAcceptedMessage",
        "JoinRejectedMessage", "NpcDialogueResult", "NpcInteractIntent", "PartyInviteIntent", "PartyLeaveIntent",
        "PartyRespondIntent", "PlayerActionMessage", "PlayerCommandMessage", "PlayerStatSpendIntent",
        "PlayerStatsUpdateIntent", "PlayerStatsUpdateResult", "QuestAbandonIntent", "QuestAcceptIntent",
        "QuestTurnInIntent", "QuickbarBindIntent", "ServerActionMessage", "ServerCharacterList", "ServerChatMessage",
        "ServerGroundItems", "ServerHelloMessage", "ServerPartyState", "ServerPlayerProgress", "ServerPlayerVitals",
        "ServerQuestLog", "ServerSnapshotMessage", "ServerTradeState", "ServerWorldClockMessage", "SkillUseIntent",
        "TerrainChunkMessage", "TradeCancelIntent", "TradeConfirmIntent", "TradeLockIntent", "TradeOfferIntent",
        "TradeRequestIntent", "TradeRespondIntent", "VendorBuyIntent", "VendorOpenedResult", "VendorSellIntent",
        "WorldChunkMessage", "WorldMutationResult"
    ];

    [NewSkillsAcceptanceFact(Id)]
    public void EveryNewFieldOfTheCastMessagesIsNamedByAWireTest()
    {
        Assert.True(Unnamed(["var c = new TransportJsonCodec(); intent.Point"], ["Point"]).Length == 0
                && Unnamed(["var c = new TransportJsonCodec(); intent.Other"], ["Point"]).Length == 1,
            $"{Id}: the search does not tell a named field from a missing one");

        string[] added =
        [
            .. BaseFields.SelectMany(row => row.Message.GetProperties(BindingFlags.Instance | BindingFlags.Public)
                .Where(p => p.SetMethod != null && p.GetCustomAttribute<JsonIgnoreAttribute>() == null)
                .Select(p => p.Name)
                .Except(row.Fields)).Distinct()
        ];
        Assert.True(added.Length > 0,
            $"{Id}: the request, the cast event, the snapshot and the join message have the fields of the base, none for the new skills");

        // A message of a new kind is part of the change too.
        string[] messages =
        [
            .. typeof(SkillUseIntent).Assembly.GetTypes()
                .Where(type => type is { IsAbstract: false, IsInterface: false }
                    && (typeof(IProtocolMessage).IsAssignableFrom(type) || typeof(IPlayerActionPayload).IsAssignableFrom(type)
                        || typeof(IActionResultPayload).IsAssignableFrom(type)))
                .Select(type => type.Name)
                .Except(BaseMessages)
        ];
        added = [.. added, .. messages];

        string[] unnamed = Unnamed(TestSources.Read(Id), added);
        Assert.True(unnamed.Length == 0, $"{Id}: no wire test outside this folder names the new fields and messages: {string.Join(", ", unnamed)}");
    }

    [NewSkillsAcceptanceFact(Id)]
    public void ARequestWithAPointSurvivesTheWireAndABrokenOneIsRefused()
    {
        // The measure on a request of the base: it goes there and back, and with a broken aim it is refused.
        Vector3 aim = new(0.25f, 0f, 0.75f);
        IPlayerActionPayload plain = Fighter.Request(Id, "skill.bolt", aim);
        Assert.True(RoundTrips(plain) && Refuses(plain, "0.75"), $"{Id}: the measure does not accept the request of the base");

        Vector3 point = new(41.25f, 1f, 43.5f);
        IPlayerActionPayload request = Fighter.Request(Id, "skill.leap-slam", aim, point);
        Assert.True(Encoding.UTF8.GetString(Encode(request)).Contains("41.25", StringComparison.Ordinal),
            $"{Id}: a cast request has no place for a target point");

        Assert.True(RoundTrips(request), $"{Id}: a request with a target point comes out of the wire changed");
        Assert.True(Refuses(request, "41.25"), $"{Id}: a request whose target point is no number is taken");
    }

    private static string[] Unnamed(IReadOnlyList<string> sources, string[] fields)
    {
        string[] wire = [.. sources.Where(source => Regex.IsMatch(source, Wire))];
        return [.. fields.Where(field => !wire.Any(source => Regex.IsMatch(source, $@"\b{field}\b")))];
    }

    private static byte[] Encode(IPlayerActionPayload payload)
    {
        PlayerActionMessage message = new(new PlayerSessionId("caster"), 5, payload);
        return new TransportJsonCodec().Encode(
            new TransportEnvelope(TransportEnvelope.CurrentProtocolVersion, message.MessageKind, 1), message);
    }

    private static bool RoundTrips(IPlayerActionPayload payload) =>
        new TransportJsonCodec().DecodeFromClient(Encode(payload)).Message is PlayerActionMessage back && back.Payload.Equals(payload);

    // Puts text where the number written as this stands, and asks whether the server's decoder refuses the frame.
    private static bool Refuses(IPlayerActionPayload payload, string number)
    {
        string json = Encoding.UTF8.GetString(Encode(payload));
        string broken = new Regex($@"(?<=[:\[,]){Regex.Escape(number)}(?=[,}}\]])").Replace(json, "\"broken\"", 1);
        Assert.True(broken != json && JsonNode.Parse(broken) != null, $"{Id}: {number} is not in the request {json}");
        try
        {
            new TransportJsonCodec().DecodeFromClient(Encoding.UTF8.GetBytes(broken));
            return false;
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or InvalidOperationException or FormatException)
        {
            return true;
        }
    }
}
