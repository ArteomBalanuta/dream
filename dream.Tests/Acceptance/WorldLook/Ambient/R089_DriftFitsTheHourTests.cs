using Dream.Tests.Support;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Ambient;

// R089: "The embers, leaves, dust and drifting mist fit the time of day." All four are there at noon or midnight, and at
// one place at least the mix at noon is not the mix at midnight. Which kind comes by night is the slice's choice. The
// bars are in Drift.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R089_DriftFitsTheHourTests
{
    [WorldLookFact("R089")]
    public void What_Drifts_Differs_Between_Noon_And_Midnight()
    {
        // The measure accepts a made-up day that fits, and refuses the same mix at both hours, a day without leaves, and
        // dust that only gets darker at night.
        Assert.Null(Drift.HourFault(MadeDay.Of(MadeDay.Fitting)));
        Assert.NotNull(Drift.HourFault(MadeDay.Of((place, _, sort) => MadeDay.Fitting(place, 12, sort))));
        Assert.NotNull(Drift.HourFault(MadeDay.Of((place, hour, sort) => sort == Sort.Leaf ? 0 : MadeDay.Fitting(place, hour, sort))));
        List<Moment> darker = MadeDay.Of((place, _, sort) => MadeDay.Fitting(place, 12, sort))
            .Select(m => m.Hour != 0 ? m : m with
            {
                Frames = [.. m.Frames.Select(f => f with { Specks = [.. f.Specks.Select(s => s.Cell == 8 ? s with { Colour = default } : s)] })]
            })
            .ToList();
        Assert.NotNull(Drift.HourFault(darker));

        string? fault = Drift.HourFault(DriftRecording.Day("R089"));

        Assert.True(fault == null, $"R089: {fault}");
    }
}
