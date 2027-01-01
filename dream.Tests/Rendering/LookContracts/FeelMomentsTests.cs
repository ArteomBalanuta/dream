using Dream.Rendering.LookContracts;
using Dream.Simulation.Inventory;
using Dream.Simulation.Runtime;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.LookContracts;

public sealed class FeelMomentsTests
{
    [Fact]
    public void Each_Moment_Reaches_Only_Its_Own_Subscriber()
    {
        SceneEventHub events = new();
        List<FeelMoments.LevelReached> levels = [];
        List<FeelMoments.LootPickedUp> pickups = [];
        List<FeelMoments.LootDropped> drops = [];
        using IDisposable level = events.Subscribe<FeelMoments.LevelReached>(levels.Add);
        using IDisposable pickup = events.Subscribe<FeelMoments.LootPickedUp>(pickups.Add);
        using IDisposable drop = events.Subscribe<FeelMoments.LootDropped>(drops.Add);

        events.Publish(new FeelMoments.LevelReached(7, new Vector3(1f, 2f, 3f)));
        events.Publish(new FeelMoments.LootPickedUp(41L, ItemRarity.Rare, new Vector3(4f, 5f, 6f), true));
        events.Publish(new FeelMoments.LootDropped(42L, ItemRarity.Uncommon, new Vector3(7f, 8f, 9f)));

        FeelMoments.LevelReached reached = Assert.Single(levels);
        Assert.Equal(7, reached.Level);
        Assert.Equal(new Vector3(1f, 2f, 3f), reached.Feet);

        FeelMoments.LootPickedUp picked = Assert.Single(pickups);
        Assert.Equal(41L, picked.ItemInstanceId);
        Assert.Equal(ItemRarity.Rare, picked.Rarity);
        Assert.Equal(new Vector3(4f, 5f, 6f), picked.Position);
        Assert.True(picked.ByLocalPlayer);

        FeelMoments.LootDropped dropped = Assert.Single(drops);
        Assert.Equal(42L, dropped.ItemInstanceId);
        Assert.Equal(ItemRarity.Uncommon, dropped.Rarity);
        Assert.Equal(new Vector3(7f, 8f, 9f), dropped.Position);
    }
}
