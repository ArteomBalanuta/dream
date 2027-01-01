using Dream.Tests.Support;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Ambient;

// R088: "The embers, leaves, dust and drifting mist fit the place." All four are there; leaves are at least twice as
// many among trees as on bare ground and embers twice as many by a brazier, and the mix of each of the three places
// differs from that of each other one. The bars are in Drift.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R088_DriftFitsThePlaceTests
{
    [WorldLookFact("R088")]
    public void What_Drifts_Differs_Between_Woods_Bare_Ground_And_A_Fire()
    {
        // The measure accepts a made-up day that fits, and refuses the same mix everywhere, leaves that do not follow the
        // trees, and dust that only gets another light from place to place.
        Assert.Null(Drift.PlaceFault(MadeDay.Of(MadeDay.Fitting)));
        Assert.NotNull(Drift.PlaceFault(MadeDay.Of((_, hour, sort) => MadeDay.Fitting(Place.BareGround, hour, sort))));
        Assert.NotNull(Drift.PlaceFault(MadeDay.Of((place, hour, sort) =>
            MadeDay.Fitting(sort == Sort.Leaf ? Place.BareGround : place, hour, sort))));
        List<Moment> relit = MadeDay.Of((_, hour, sort) => MadeDay.Fitting(Place.BareGround, hour, sort))
            .Select(m => m.Place == Place.BareGround ? m : m with
            {
                Frames = [.. m.Frames.Select(f => f with { Specks = [.. f.Specks.Select(s => s.Cell == 8 ? s with { Colour = default } : s)] })]
            })
            .ToList();
        Assert.False(Drift.Differ(relit.Where(m => m.Place == Place.Woods), relit.Where(m => m.Place == Place.BareGround)));

        string? fault = Drift.PlaceFault(DriftRecording.Day("R088"));

        Assert.True(fault == null, $"R088: {fault}");
    }
}
