using Dream.Tests.Support;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Moments;

// R079: a rise in level gives particles once; a join or a rejoin gives none (scenario 4).
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R079_LevelUpShowsParticlesTests
{
    // Own reading: a level gained is worth more than a handful of particles, so eight above the most there was before.
    private const int Burst = 8;

    [WorldLookFact("R079")]
    public void Level_Up_Shows_Particles_Once()
    {
        Bursts.ProveOnce("R079", Burst);
        MomentRecording record = MomentRecording.For("R079");
        Assert.True(record.LevelAfter > record.LevelBefore, "R079: looked for a level gained; the level did not rise");
        Bursts.AssertQuiet("R079", "after the join", record.Join, Burst);
        Bursts.AssertQuiet("R079", "after a rejoin above level 1", record.RejoinAtPlayer, Burst);

        string? wrong = Bursts.Once(Bursts.Particles(record.LevelUp, record.Join, Burst));

        Assert.True(
            wrong == null,
            $"R079: looked for one burst of at least {Burst} more particles at the player after level {record.LevelBefore} became " +
            $"{record.LevelAfter}; measured {wrong} ({record.Join.Max(s => s.Particles)} particles at most before, " +
            $"{record.LevelUp.Max(s => s.Particles)} at most after)");
    }
}
