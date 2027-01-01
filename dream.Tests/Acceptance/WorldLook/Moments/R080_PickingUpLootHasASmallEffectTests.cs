using Dream.Tests.Support;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Moments;

// R080: an item picked up gives a small effect once at its place; an item already lying gives none, also after a join
// (scenario 4). Particles or a light count: the picture alone would also change with the item itself.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R080_PickingUpLootHasASmallEffectTests
{
    // Own reading: "small" still has to be seen, so three particles above the most there was at the place before.
    private const int Few = 3;

    [WorldLookFact("R080")]
    public void Picking_Up_Loot_Has_A_Small_Effect_Once_At_Its_Place()
    {
        Bursts.ProveOnce("R080", Few);
        MomentRecording record = MomentRecording.For("R080");
        Assert.True(record.PickupDistance > 2f, $"R080: looked for an item taken from a distance; the player stood {record.PickupDistance:0.0} m away");
        Bursts.AssertQuiet("R080", "at an item that comes back into view", record.BackInView, Few);
        Bursts.AssertQuiet("R080", "at an item already lying at a join", record.RejoinAtItem, Few);

        List<bool> particles = Bursts.Particles(record.Pickup, record.BeforePickup, Few);
        List<bool> light = Bursts.Light(record.Pickup, record.BeforePickup);
        string? wrong = Bursts.Once([.. particles.Zip(light, (p, l) => p || l)]);

        Assert.True(
            wrong == null,
            $"R080: looked for one small effect at the place of the item picked up; measured {wrong} " +
            $"(particles {record.BeforePickup.Max(s => s.Particles)} at most before and {record.Pickup.Max(s => s.Particles)} after, " +
            $"lights {record.BeforePickup.Max(s => s.Lights)} and {record.Pickup.Max(s => s.Lights)})");
    }
}
