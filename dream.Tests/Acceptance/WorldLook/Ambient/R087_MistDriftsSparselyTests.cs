using Dream.Tests.Support;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Ambient;

// R087: "Drifting mist appears in the world, sparse." Over a simulated day of the real scene they appear, drift, and use no more than a small
// part of the particle pool. The bars and how a particle is told apart are in Drift.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R087_MistDriftsSparselyTests
{
    [WorldLookFact("R087")]
    public void Mist_Drifts_Through_The_World_And_Stays_Sparse()
    {
        // The measure accepts a made-up day that has them, and refuses one without them, one where they stand still and
        // one where they fill the pool.
        Assert.Null(Drift.Fault(MadeDay.Of(MadeDay.Fitting), Sort.Puff));
        Assert.NotNull(Drift.Fault(MadeDay.Of((place, hour, sort) => sort == Sort.Puff ? 0 : MadeDay.Fitting(place, hour, sort)), Sort.Puff));
        Assert.NotNull(Drift.Fault(MadeDay.Of(MadeDay.Fitting, speed: 0f), Sort.Puff));
        Assert.NotNull(Drift.Fault(MadeDay.Of((_, _, sort) => sort == Sort.Puff ? Drift.MostOfOneSort + 1 : 0), Sort.Puff));

        string? fault = Drift.Fault(DriftRecording.Day("R087"), Sort.Puff);

        Assert.True(fault == null, $"R087: {fault}");
    }
}
