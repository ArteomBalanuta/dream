using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.History;

public sealed class R017_DaylightLandsFirstTests
{
    [WorldLookFact("R017")]
    public void Daylight_Lands_Before_The_Work_Judged_Under_It()
    {
        SourceFile day = MadeUp.Code("Look", "DayLook now = DayLook.At(hour);");
        SourceFile fire = MadeUp.Code("Fire", "Vector3 flame = FirePoints.Flame(light);");
        Assert.True(MadeUp.Judge(Signs.DaylightFirst, [day], [fire]) == null, "R017: the measure refuses a good history");
        Assert.True(MadeUp.Judge(Signs.DaylightFirst, [fire], [day]) != null, "R017: the measure accepts fire before daylight");

        string? fault = Signs.DaylightFirst(Landings.OfRepository("R017"));

        // Origin of the order: spec 8, "First 2.1".
        Assert.True(fault == null, $"R017: looked for a use of DayLook in a landing no later than the first use of FirePoints, ContactShades, ScreenKick or FeelMoments, measured: {fault}");
    }
}
