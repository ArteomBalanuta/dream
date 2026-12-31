using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.History;

public sealed class R150_LargestVisibleGainFirstTests
{
    [WorldLookFact("R150")]
    public void The_Daylight_Comes_First()
    {
        // Origin: spec 8 puts the largest visible gain first and judges the daylight (2.1) to be it.
        SourceFile day = MadeUp.Code("Look", "DayLook now = DayLook.At(hour);");
        SourceFile kick = MadeUp.Code("Feel", "_screenKick.Set(shift);");
        Assert.True(MadeUp.Judge(Signs.DaylightFirst, [day], [kick]) == null, "R150: the measure refuses a good history");
        Assert.True(MadeUp.Judge(Signs.DaylightFirst, [kick], [day]) != null, "R150: the measure accepts a kick before daylight");

        string? fault = Signs.DaylightFirst(Landings.OfRepository("R150"));

        Assert.True(fault == null, $"R150: looked for the daylight (a use of DayLook) as the first of the visible work, measured: {fault}");
    }
}
