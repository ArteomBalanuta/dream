using Dream.Tests.Support;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Moments;

// R081: an item dropped gives a small effect once at its place; an item already lying gives none, also after a join
// (scenario 4). Particles or a light count: the picture alone would also change with the item itself.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R081_DroppingLootHasASmallEffectTests
{
    // Own reading: "small" still has to be seen, so three particles above the most there was at the place before.
    private const int Few = 3;

    [WorldLookFact("R081")]
    public void Dropping_Loot_Has_A_Small_Effect_Once_At_Its_Place()
    {
        Bursts.ProveOnce("R081", Few);
        MomentRecording record = MomentRecording.For("R081");
        Bursts.AssertQuiet("R081", "at an item that comes back into view", record.BackInView, Few);
        Bursts.AssertQuiet("R081", "at an item already lying at a join", record.RejoinAtItem, Few);

        List<bool> particles = Bursts.Particles(record.Drop, record.BeforeDrop, Few);
        List<bool> light = Bursts.Light(record.Drop, record.BeforeDrop);
        string? wrong = Bursts.Once([.. particles.Zip(light, (p, l) => p || l)]);

        Assert.True(
            wrong == null,
            $"R081: looked for one small effect at the place of the item dropped; measured {wrong} " +
            $"(particles {record.BeforeDrop.Max(s => s.Particles)} at most before and {record.Drop.Max(s => s.Particles)} after, " +
            $"lights {record.BeforeDrop.Max(s => s.Lights)} and {record.Drop.Max(s => s.Lights)})");
    }
}
