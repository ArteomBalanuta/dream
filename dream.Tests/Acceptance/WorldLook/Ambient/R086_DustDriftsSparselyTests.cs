using Dream.Tests.Support;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Ambient;

// R086: "Dust drifts through the world, sparse." Over a simulated day of the real scene they appear, drift, and use no more than a small
// part of the particle pool. The bars and how a particle is told apart are in Drift.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R086_DustDriftsSparselyTests
{
    [WorldLookFact("R086")]
    public void Dust_Drifts_Through_The_World_And_Stays_Sparse()
    {
        // The measure accepts a made-up day that has them, and refuses one without them, one where they stand still and
        // one where they fill the pool.
        Assert.Null(Drift.Fault(MadeDay.Of(MadeDay.Fitting), Sort.Dust));
        Assert.NotNull(Drift.Fault(MadeDay.Of((place, hour, sort) => sort == Sort.Dust ? 0 : MadeDay.Fitting(place, hour, sort)), Sort.Dust));
        Assert.NotNull(Drift.Fault(MadeDay.Of(MadeDay.Fitting, speed: 0f), Sort.Dust));
        Assert.NotNull(Drift.Fault(MadeDay.Of((_, _, sort) => sort == Sort.Dust ? Drift.MostOfOneSort + 1 : 0), Sort.Dust));

        string? fault = Drift.Fault(DriftRecording.Day("R086"), Sort.Dust);

        Assert.True(fault == null, $"R086: {fault}");
    }
}
