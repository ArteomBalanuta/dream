using OpenTK.Mathematics;
using Xunit;
using Dream.Multiplayer.Protocol;
using Dream.Multiplayer.Sessions;
using Dream.Rendering.Drops;
using Dream.Simulation.Content;
using Dream.Simulation.Inventory;
using Dream.Simulation.Runtime;
using Dream.Simulation.World;
using Dream.Tests.Simulation.Runtime;
using Dream.Tests.Support;

namespace Dream.Tests.Simulation.Inventory;

// Ground drops, the guards around explicit pickup: no walk-over pickup, the 4 m range edge, a full bag keeps the
// claim, the claim lapse for another player, and every shipped item drawing as something other than the fallback sack.
public sealed class GroundDropsPickupGuardTests
{
    private const string Alice = "Alice";
    private const string Bob = "Bob";
    private const string Kind = "gear.iron-band";
    private const ulong Start = 1000;

    private static readonly Vector3 Spot = new(10f, 1.5f, 10f);

    private static PlayerInventoryService Service()
    {
        PlayerInventoryService service = new(worldPersistence: null, writes: null, objectIds: new ObjectIdAllocator());
        Assert.True(service.Ensure(Alice));
        Assert.True(service.Ensure(Bob));
        return service;
    }

    private static GroundItemSnapshot DropFor(PlayerInventoryService service, string claimant)
    {
        Assert.True(service.TryDropRolled(Kind, ItemRarity.Common, new ItemRollSeed(1, 2, 3, 4, 0), Spot, claimant, 7, Start));
        List<GroundItemSnapshot> all = [];
        service.CaptureGroundItems(all);
        return Assert.Single(all);
    }

    [Fact]
    public void AKillerStandingOnTheKillSpot_GetsNothingInTheBag_AcrossManyTicks_UntilAPickupIntentArrives()
    {
        PlayerSessionId killer = new("gd-walkover");
        using WorldSessionRuntime runtime = WaveIRuntimeKit.CreateRuntime();
        runtime.LootContent = WaveIRuntimeKit.AlwaysDropCatalog(drops: 2, kinds: [Kind]);
        ConnectedPlayer player = runtime.AttachRemoteSession(killer, killer.Value);
        string key = player.CharacterKey.Value;
        Assert.True(runtime.InventoryService.Ensure(key));
        string layout = runtime.InventoryService.BuildSnapshot(key).Layout();
        Vector3 spot = WaveIRuntimeKit.FarStart;

        runtime.GrantLoot(killer, "Wolf", enemyActorId: 5000, tick: 10, spot);
        WaveIRuntimeKit.Target(runtime, killer.Value).SetWorldPosition(spot);

        ulong tick = 10;
        WaveIRuntimeKit.Tick(runtime, ref tick, 200);

        Assert.Equal(layout, runtime.InventoryService.BuildSnapshot(key).Layout());
        List<GroundItemSnapshot> ground = GroundPickupKit.Ground(runtime);
        Assert.Equal(2, ground.Count);

        Assert.Equal(2, GroundPickupKit.PickUpAll(runtime, killer));
        Assert.NotEqual(layout, runtime.InventoryService.BuildSnapshot(key).Layout());
        Assert.Empty(GroundPickupKit.Ground(runtime));
    }

    [Fact]
    public void APickupBeyondFourMetres_IsRefused_AndTheItemStays_ButExactlyFourMetresIsAccepted()
    {
        PlayerInventoryService service = Service();
        GroundItemSnapshot item = DropFor(service, Alice);

        Vector3 beyond = Spot + new Vector3(PlayerInventoryService.GroundPickupRange + 0.05f, 0f, 0f);
        Assert.Equal(InventoryEquipOutcome.TooFar, service.TryPickUpGround(Alice, item.ItemInstanceId, beyond, Start));
        Assert.True(service.IsOnGround(item.ItemInstanceId));
        Assert.Equal(1, service.GroundItemCount);

        Vector3 edge = Spot + new Vector3(PlayerInventoryService.GroundPickupRange, 0f, 0f);
        Assert.Equal(InventoryEquipOutcome.Equipped, service.TryPickUpGround(Alice, item.ItemInstanceId, edge, Start));
        Assert.Equal(0, service.GroundItemCount);
    }

    [Fact]
    public void APickupWithAFullBackpack_LeavesTheItemOnTheGround_StillClaimed_AgainstAnotherPlayer()
    {
        PlayerInventoryService service = Service();
        GroundItemSnapshot item = DropFor(service, Alice);
        service.FillBagLeaving(Alice, freeCells: 0);

        Assert.Equal(InventoryEquipOutcome.BackpackFull, service.TryPickUpGround(Alice, item.ItemInstanceId, Spot, Start + 1));

        Assert.True(service.IsOnGround(item.ItemInstanceId));
        List<GroundItemSnapshot> all = [];
        service.CaptureGroundItems(all);
        GroundItemSnapshot after = Assert.Single(all);
        Assert.Equal(item.ClaimantActorId, after.ClaimantActorId);
        Assert.NotEqual(0, after.ClaimantActorId);
        Assert.Equal(item.ClaimExpiresTick, after.ClaimExpiresTick);
        Assert.Equal(InventoryEquipOutcome.NotYours, service.TryPickUpGround(Bob, item.ItemInstanceId, Spot, Start + 1));
    }

    [Fact]
    public void AnotherPlayer_IsRefusedBeforeTheClaimExpires_AndAcceptedFromTheExpiryTick_WithoutAStep()
    {
        PlayerInventoryService service = Service();
        GroundItemSnapshot item = DropFor(service, Alice);
        ulong expiry = Start + PlayerInventoryService.GroundClaimTicks;

        Assert.Equal(InventoryEquipOutcome.NotYours, service.TryPickUpGround(Bob, item.ItemInstanceId, Spot, expiry - 1));
        Assert.True(service.IsOnGround(item.ItemInstanceId));
        Assert.Equal(InventoryEquipOutcome.Equipped, service.TryPickUpGround(Bob, item.ItemInstanceId, Spot, expiry));
        Assert.Equal(0, service.GroundItemCount);
    }

    [Fact]
    public void EveryShippedItem_ResolvesToAModelThatIsNotTheFallbackSack()
    {
        foreach (ItemDefinition item in ContentCatalog.Shipped.Items)
        {
            Assert.NotEqual(GroundDropModel.Sack, GroundDropCatalog.Resolve(item.Key).Model);
        }
    }
}
