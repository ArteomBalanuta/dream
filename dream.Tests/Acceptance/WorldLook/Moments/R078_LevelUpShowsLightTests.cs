using Dream.Tests.Support;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Moments;

// R078: a rise in level gives light once; a join or a rejoin gives none (scenario 4). The test raises the level on the
// server and publishes nothing itself.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R078_LevelUpShowsLightTests
{
    [WorldLookFact("R078")]
    public void Level_Up_Shows_Light_Once()
    {
        Bursts.ProveOnce("R078", 1);
        MomentRecording record = MomentRecording.For("R078");
        Assert.True(record.LevelAfter > record.LevelBefore, "R078: looked for a level gained; the level did not rise");
        Bursts.AssertQuiet("R078", "after the join", record.Join, int.MaxValue / 2);
        Bursts.AssertQuiet("R078", "after a rejoin above level 1", record.RejoinAtPlayer, int.MaxValue / 2);

        List<Sample> baseline = [.. record.Join];
        string? wrong = Bursts.Once(Bursts.Light(record.LevelUp, baseline));

        Assert.True(
            wrong == null,
            $"R078: looked for one burst of light at the player after level {record.LevelBefore} became {record.LevelAfter}; measured {wrong} " +
            $"(new lights {record.LevelUp.Max(s => s.Lights) - baseline.Max(s => s.Lights)}, brightness " +
            $"{baseline.Max(s => s.Luma):0.000} at most before and {record.LevelUp.Max(s => s.Luma):0.000} at most after)");
    }
}
