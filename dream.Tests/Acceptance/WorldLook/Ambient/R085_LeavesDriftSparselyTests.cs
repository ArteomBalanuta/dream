using Dream.Tests.Support;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Ambient;

// R085: "Leaves drift through the world, sparse." Over a simulated day of the real scene they appear, drift, and use no more than a small
// part of the particle pool. The bars and how a particle is told apart are in Drift.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R085_LeavesDriftSparselyTests
{
    [WorldLookFact("R085")]
    public void Leaves_Drift_Through_The_World_And_Stay_Sparse()
    {
        // The measure accepts a made-up day that has them, and refuses one without them, one where they stand still and
        // one where they fill the pool.
        Assert.Null(Drift.Fault(MadeDay.Of(MadeDay.Fitting), Sort.Leaf));
        Assert.NotNull(Drift.Fault(MadeDay.Of((place, hour, sort) => sort == Sort.Leaf ? 0 : MadeDay.Fitting(place, hour, sort)), Sort.Leaf));
        Assert.NotNull(Drift.Fault(MadeDay.Of(MadeDay.Fitting, speed: 0f), Sort.Leaf));
        Assert.NotNull(Drift.Fault(MadeDay.Of((_, _, sort) => sort == Sort.Leaf ? Drift.MostOfOneSort + 1 : 0), Sort.Leaf));

        string? fault = Drift.Fault(DriftRecording.Day("R085"), Sort.Leaf);

        Assert.True(fault == null, $"R085: {fault}");
    }
}
