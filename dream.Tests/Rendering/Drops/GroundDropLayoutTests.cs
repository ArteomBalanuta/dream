using Dream.Client.Replication;
using Dream.Multiplayer.Protocol;
using Dream.Rendering.Core;
using Dream.Rendering.Drops;
using Dream.Simulation.Inventory;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.Drops;

public sealed class GroundDropLayoutTests
{
    private static readonly Vector3 Focus = Vector3.Zero;

    private static ViewFrustum IsoFrustum() => ViewFrustum.FromViewAndProjection(
        Matrix4.LookAt(new Vector3(10f, 10f, 10f), Focus, Vector3.UnitY),
        Matrix4.CreatePerspectiveFieldOfView(0.9f, 1.6f, 0.1f, 600f));

    private static ClientGroundItemCache CacheWith(params GroundItemSnapshot[] items)
    {
        ClientGroundItemCache cache = new();
        cache.Apply(new ServerGroundItems(true, items, []));
        return cache;
    }

    private static GroundItemSnapshot Item(long id, string kind, float x, float z, ItemRarity rarity = ItemRarity.Common) =>
        new(id, kind, rarity, new Vector3(x, 0f, z), 0, 0);

    [Fact]
    public void Yaw_IsDeterministic_InRange_AndAdjacentIdsDiffer()
    {
        int same = 0;
        for (long id = 1; id < 400; id++)
        {
            float yaw = GroundDropLayout.YawDegrees(id);
            Assert.Equal(yaw, GroundDropLayout.YawDegrees(id));
            Assert.InRange(yaw, 0f, 359.999f);
            if (yaw == GroundDropLayout.YawDegrees(id + 1))
            {
                same++;
            }
        }

        Assert.True(same < 5, $"{same} adjacent ids share a heading");
    }

    [Fact]
    public void ADropInView_IsCollected_WithItsModelScaleAndRarity()
    {
        List<GroundDropInstance> drops = new();
        ViewFrustum frustum = IsoFrustum();

        GroundDropLayout.Collect(CacheWith(Item(7, "gear.greatsword", 1f, 1f, ItemRarity.Rare)), Focus, in frustum, drops);

        GroundDropInstance drop = Assert.Single(drops);
        Assert.Equal(GroundDropModel.Blade, drop.Model);
        Assert.Equal(1.3f, drop.Scale);
        Assert.Equal(ItemRarity.Rare, drop.Rarity);
        Assert.Equal(GroundDropLayout.YawDegrees(7), drop.YawDegrees);
        Assert.Equal(new Vector3(1f, 0f, 1f), drop.Position);
    }

    [Fact]
    public void FarDrops_AndDropsOutsideTheFrustum_AreCulled()
    {
        List<GroundDropInstance> drops = new();
        ViewFrustum frustum = IsoFrustum();
        // 500 m away, and 30 m behind the camera (inside the draw distance, outside the frustum).
        ClientGroundItemCache ground = CacheWith(
            Item(1, "tool.torch", 3f, 3f), Item(2, "tool.torch", 500f, 0f), Item(3, "tool.torch", 30f, 30f));

        GroundDropLayout.Collect(ground, Focus, in frustum, drops);

        Assert.Equal(1, drops.Count);
        Assert.Equal(new Vector3(3f, 0f, 3f), drops[0].Position);
    }

    [Fact]
    public void TheDrops_AreSortedByModel_SoEachModelIsOneRun()
    {
        List<GroundDropInstance> drops = new();
        ViewFrustum frustum = IsoFrustum();
        ClientGroundItemCache ground = CacheWith(
            Item(1, "potion.mana", 1f, 1f), Item(2, "gear.long-sword", 2f, 1f), Item(3, "potion.health", 1f, 2f),
            Item(4, "gear.iron-dagger", 2f, 2f), Item(5, "gear.short-sword", 3f, 1f), Item(6, "potion.mana", 3f, 2f));

        GroundDropLayout.Collect(ground, Focus, in frustum, drops);

        Assert.Equal(6, drops.Count);
        for (int i = 1; i < drops.Count; i++)
        {
            Assert.True((int)drops[i - 1].Model <= (int)drops[i].Model);
        }

        Assert.Equal(2, drops.Count(d => d.Model == GroundDropModel.PotionMana));
    }

    [Fact]
    public void WithinOneModel_TheOrderIsByInstanceId_WhateverTheCacheOrder()
    {
        List<GroundDropInstance> drops = new();
        ViewFrustum frustum = IsoFrustum();
        long[] ids = [40, 7, 23, 3, 91, 12, 55, 18, 2, 77, 31, 64, 9, 26, 48, 5, 70, 15, 36, 84];
        GroundItemSnapshot[] items = ids.Select((id, n) => Item(id, "potion.mana", 1f + (n % 5), 1f + (n / 5))).ToArray();

        GroundDropLayout.Collect(CacheWith(items), Focus, in frustum, drops);

        Assert.Equal(ids.Length, drops.Count);
        Assert.Equal(ids.Order().ToArray(), drops.Select(d => d.ItemInstanceId).ToArray());
    }

    [Fact]
    public void CollectingSeveralDrops_AllocatesNothingOnceWarm()
    {
        List<GroundDropInstance> drops = new();
        ViewFrustum frustum = IsoFrustum();
        ClientGroundItemCache ground = CacheWith(
            Item(1, "potion.mana", 1f, 1f), Item(2, "gear.long-sword", 2f, 1f), Item(3, "potion.health", 1f, 2f),
            Item(4, "gear.iron-dagger", 2f, 2f), Item(5, "gear.short-sword", 3f, 1f), Item(6, "potion.mana", 3f, 2f));
        for (int i = 0; i < 5; i++)
        {
            GroundDropLayout.Collect(ground, Focus, in frustum, drops);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 20; i++)
        {
            GroundDropLayout.Collect(ground, Focus, in frustum, drops);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal(6, drops.Count);
    }

    [Fact]
    public void TheRingLift_IsZeroToThreeMillimetres_AndAdjacentIdsDiffer()
    {
        for (long id = -20; id < 400; id++)
        {
            float lift = GroundDropLayout.RingLift(id);
            Assert.InRange(lift, 0f, 0.0030001f);
            Assert.Equal(lift, GroundDropLayout.RingLift(id));
            Assert.NotEqual(lift, GroundDropLayout.RingLift(id + 1));
        }
    }

    [Fact]
    public void CollectingAgain_ClearsTheDestination()
    {
        List<GroundDropInstance> drops = new();
        ViewFrustum frustum = IsoFrustum();

        GroundDropLayout.Collect(CacheWith(Item(1, "tool.torch", 1f, 1f)), Focus, in frustum, drops);
        GroundDropLayout.Collect(new ClientGroundItemCache(), Focus, in frustum, drops);

        Assert.Empty(drops);
    }
}
