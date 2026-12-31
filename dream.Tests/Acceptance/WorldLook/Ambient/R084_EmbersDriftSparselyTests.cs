using Dream.Tests.Support;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Ambient;

// R084: "Embers drift through the world, sparse." Over a simulated day of the real scene they appear, drift, and use no more than a small
// part of the particle pool. The bars and how a particle is told apart are in Drift.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R084_EmbersDriftSparselyTests
{
    [WorldLookFact("R084")]
    public void Embers_Drift_Through_The_World_And_Stay_Sparse()
    {
        // The measure accepts a made-up day that has them, and refuses one without them, one where they stand still and
        // one where they fill the pool.
        Assert.Null(Drift.Fault(MadeDay.Of(MadeDay.Fitting), Sort.Ember));
        Assert.NotNull(Drift.Fault(MadeDay.Of((place, hour, sort) => sort == Sort.Ember ? 0 : MadeDay.Fitting(place, hour, sort)), Sort.Ember));
        Assert.NotNull(Drift.Fault(MadeDay.Of(MadeDay.Fitting, speed: 0f), Sort.Ember));
        Assert.NotNull(Drift.Fault(MadeDay.Of((_, _, sort) => sort == Sort.Ember ? Drift.MostOfOneSort + 1 : 0), Sort.Ember));

        string? fault = Drift.Fault(DriftRecording.Day("R084"), Sort.Ember);

        Assert.True(fault == null, $"R084: {fault}");
    }
}
