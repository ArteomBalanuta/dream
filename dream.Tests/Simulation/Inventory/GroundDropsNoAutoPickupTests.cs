using OpenTK.Mathematics;
using Xunit;
using Dream.Multiplayer.Protocol;
using Dream.Multiplayer.Sessions;
using Dream.Server.Persistence;
using Dream.Simulation.Characters;
using Dream.Simulation.Inventory;
using Dream.Simulation.Runtime;
using Dream.Simulation.World;
using Dream.Tests.Simulation.Runtime;
using Dream.Tests.Support;

namespace Dream.Tests.Simulation.Inventory;

// Ground drops: kill loot is never put into the backpack by the server, only on the ground, and the pieces
// that make explicit pickup work (the fixed-item drop, the pickup read, the claim rebind on rejoin).
public sealed class GroundDropsNoAutoPickupTests
{
    private const string Alice = "Alice";
    private const ulong Start = 1000;

    private static readonly Vector3 Spot = new(10f, 1.5f, 10f);

    private static PlayerInventoryService Service()
    {
        PlayerInventoryService service = new(worldPersistence: null, writes: null, objectIds: new ObjectIdAllocator());
        Assert.True(service.Ensure(Alice));
        return service;
    }

    private static List<GroundItemSnapshot> All(PlayerInventoryService service)
    {
        List<GroundItemSnapshot> all = [];
        service.CaptureGroundItems(all);
        return all;
    }

    [Fact]
    public void TwoPickupsOfTheSameIdInOneTick_FirstWins_SecondIsItemGone()
    {
        PlayerInventoryService service = Service();
        Assert.True(service.TryDropRolled("gear.iron-band", ItemRarity.Rare, new ItemRollSeed(1, 2, 3, 4, 0), Spot, Alice, 7, Start));
        long id = Assert.Single(All(service)).ItemInstanceId;

        Assert.Equal(InventoryEquipOutcome.Equipped, service.TryPickUpGround(Alice, id, Spot, Start));
        Assert.Equal(InventoryEquipOutcome.ItemGone, service.TryPickUpGround(Alice, id, Spot, Start));
        Assert.Equal(0, service.GroundItemCount);
    }

    [Fact]
    public void TryGetGroundItem_ReadsKindAndRarity_UntilThePickupRemovesIt()
    {
        PlayerInventoryService service = Service();
        Assert.True(service.TryDropRolled("gear.iron-band", ItemRarity.Rare, new ItemRollSeed(1, 2, 3, 4, 0), Spot, Alice, 7, Start));
        long id = Assert.Single(All(service)).ItemInstanceId;

        Assert.True(service.TryGetGroundItem(id, out string kind, out ItemRarity rarity));
        Assert.Equal("gear.iron-band", kind);
        Assert.Equal(ItemRarity.Rare, rarity);

        Assert.Equal(InventoryEquipOutcome.Equipped, service.TryPickUpGround(Alice, id, Spot, Start));
        Assert.False(service.TryGetGroundItem(id, out _, out _));
        Assert.False(service.TryGetGroundItem(999_999, out _, out _));
    }

    [Fact]
    public void TryDropFixed_PutsAnItemWithNoRollsOnTheGround_ClaimedAndPickable_AndRefusesRollableAndUnknownKinds()
    {
        PlayerInventoryService service = Service();

        Assert.True(service.TryDropFixed("tool.torch", Spot, Alice, 7, Start));
        Assert.True(service.TryDropFixed("potion.health", Spot, null, 0, Start));
        Assert.False(service.TryDropFixed("gear.iron-band", Spot, Alice, 7, Start));
        Assert.False(service.TryDropFixed("no.such.item", Spot, Alice, 7, Start));
        Assert.False(service.TryDropFixed("tool.torch", new Vector3(float.NaN, 0f, 0f), Alice, 7, Start));

        List<GroundItemSnapshot> ground = All(service);
        Assert.Equal(2, ground.Count);
        GroundItemSnapshot torch = ground.Single(item => item.ItemKind == "tool.torch");
        Assert.Equal(7, torch.ClaimantActorId);
        Assert.Equal(Start + PlayerInventoryService.GroundClaimTicks, torch.ClaimExpiresTick);
        Assert.Equal(ItemRarity.Common, torch.Rarity);
        Assert.Equal(0, ground.Single(item => item.ItemKind == "potion.health").ClaimantActorId);
        Assert.Equal(InventoryEquipOutcome.Equipped, service.TryPickUpGround(Alice, torch.ItemInstanceId, Spot, Start));
    }

    [Fact]
    public void RebindGroundClaims_MovesOnlyTheCharactersLiveClaims_ToTheNewActor_AndQueuesAnUpsert()
    {
        PlayerInventoryService service = Service();
        Assert.True(service.TryDropFixed("tool.torch", Spot, Alice, 7, Start));
        Assert.True(service.TryDropFixed("tool.torch", Spot, "Bob", 8, Start));
        Assert.True(service.TryDropFixed("tool.torch", Spot, null, 0, Start));
        service.DrainGroundDeltas([], []);
        Assert.False(service.HasPendingGroundDeltas);

        service.RebindGroundClaims(Alice, 42);

        List<GroundItemSnapshot> ground = All(service);
        Assert.Equal(1, ground.Count(item => item.ClaimantActorId == 42));
        Assert.Equal(1, ground.Count(item => item.ClaimantActorId == 8));
        Assert.Equal(1, ground.Count(item => item.ClaimantActorId == 0));
        List<GroundItemSnapshot> upserts = [];
        service.DrainGroundDeltas(upserts, []);
        Assert.Equal(42, Assert.Single(upserts).ClaimantActorId);

        // Nothing changed the second time: no needless upsert.
        service.RebindGroundClaims(Alice, 42);
        Assert.False(service.HasPendingGroundDeltas);
    }

    [Fact]
    public void AKill_IntoABagWithRoom_StillDropsOnTheGround_AndPutsNothingInTheBag()
    {
        PlayerSessionId killer = new("nap-killer");
        using WorldSessionRuntime runtime = WaveIRuntimeKit.CreateRuntime();
        runtime.LootContent = WaveIRuntimeKit.AlwaysDropCatalog(drops: 3, kinds: ["gear.iron-band"]);
        ConnectedPlayer player = runtime.AttachRemoteSession(killer, killer.Value);
        string key = player.CharacterKey.Value;
        Assert.True(runtime.InventoryService.Ensure(key));
        Assert.True(runtime.InventoryService.BuildSnapshot(key).FreeCells() > 3);
        string layout = runtime.InventoryService.BuildSnapshot(key).Layout();

        runtime.GrantLoot(killer, "Wolf", enemyActorId: 5000, tick: 10, new Vector3(20f, 2f, 20f));

        Assert.Equal(layout, runtime.InventoryService.BuildSnapshot(key).Layout());
        List<GroundItemSnapshot> ground = GroundPickupKit.Ground(runtime);
        Assert.Equal(3, ground.Count);
        Assert.All(ground, item => Assert.Equal(player.ActorId, item.ClaimantActorId));
        List<SessionInventoryPush> pushes = [];
        runtime.DrainInventoryPushesInto(pushes);
        InventoryPushMessage push = Assert.Single(pushes).Message;
        Assert.Null(push.Inventory);
        Assert.Equal(3, push.Notices.Count(notice => notice.Lost && !notice.Gone));
    }

    [Fact]
    public void ARejoin_RebindsTheCharactersClaimsToTheNewActorId_OnTheProductionRepository()
    {
        using Dream.Tests.Server.Persistence.Migrations.MigrationTestDatabase db = new();
        db.Schema.EnsureSchema();
        PlayerSessionId session = new("nap-rejoin");
        const string Key = "nap-rejoin-key";
        using WaveIRuntimeKit.RealRun run = new(db);
        ConnectedPlayer first = run.Runtime.AttachRemoteSession(session, "Rejoiner", new CharacterKey(Key));
        run.Runtime.RestorePersistedPlayerState(session, Key, "Rejoiner", account: null);
        run.Runtime.LootContent = WaveIRuntimeKit.AlwaysDropCatalog(drops: 1);
        run.Runtime.GrantLoot(session, "Wolf", enemyActorId: 5000, tick: 10, WaveIRuntimeKit.FarStart);
        GroundItemSnapshot dropped = Assert.Single(GroundPickupKit.Ground(run.Runtime));
        Assert.Equal(first.ActorId, dropped.ClaimantActorId);

        run.Runtime.DetachRemoteSession(session);
        // Another connection takes a seat in between, so the returning character cannot get its old actor id back.
        run.Runtime.AttachRemoteSession(new PlayerSessionId("nap-other"), "Other");
        ConnectedPlayer second = run.Runtime.AttachRemoteSession(session, "Rejoiner", new CharacterKey(Key));
        run.Runtime.RestorePersistedPlayerState(session, Key, "Rejoiner", account: null);

        Assert.NotEqual(first.ActorId, second.ActorId);
        GroundItemSnapshot after = Assert.Single(GroundPickupKit.Ground(run.Runtime));
        Assert.Equal(dropped.ItemInstanceId, after.ItemInstanceId);
        Assert.Equal(second.ActorId, after.ClaimantActorId);
        List<GroundItemSnapshot> upserts = [];
        run.Runtime.DrainGroundDeltas(upserts, []);
        Assert.Contains(upserts, item => item.ItemInstanceId == dropped.ItemInstanceId && item.ClaimantActorId == second.ActorId);
    }
}
