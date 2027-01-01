using Dream.Rendering.Lighting;
using Dream.Tests.Support;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Sun;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R019_EachTimeOfDayHasItsDirectionTests
{
    [WorldLookFact("R019")]
    public void Dawn_And_Dusk_Light_From_Different_Sides_And_The_Direction_Changes_Without_A_Jump()
    {
        SunDay day = SunDay.For("R019");

        FrameLighting east = SurfaceLight.Example(new Vector3(1f, 0.2f, 0f), 0.8f);
        FrameLighting west = SurfaceLight.Example(new Vector3(-1f, 0.2f, 0f), 0.8f);
        Assert.True(OtherSides(east, west), "R019: the measure refuses a dawn from the east and a dusk from the west");
        Assert.False(OtherSides(east, east), "R019: the measure accepts dawn and dusk from one side");
        Assert.True(TimesOfDay.Alike([east, east, west, west]).Count > 0, "R019: the measure accepts two times of day with one light");
        Assert.True(TimesOfDay.LargestStep([east, west]) > TimesOfDay.MostStep, "R019: the measure accepts a light that jumps across the sky");

        FrameLighting white = SurfaceLight.Example(new Vector3(0.5f, 1f, 0f), 0.8f);
        FrameLighting blue = SurfaceLight.Example(new Vector3(0.5f, 1f, 0f), 0.2f, sunColor: new Vector3(0.6f, 0.7f, 1f));
        Assert.True(TimesOfDay.OneDirection(white, blue), "R019: the measure accepts two colours of light from one side as two directions");
        Assert.False(TimesOfDay.OneDirection(east, west), "R019: the measure refuses two lights from opposite sides");

        List<string> alike = TimesOfDay.Alike([day.AtDawn, day.AtNoon, day.AtDusk, day.AtNight]);
        Assert.True(alike.Count == 0, $"R019: looked for a light of its own at dawn, noon, dusk and night; measured {string.Join("; ", alike)}");
        Assert.True(
            OtherSides(day.AtDawn, day.AtDusk),
            $"R019: looked for dawn and dusk light from different sides; measured {SurfaceLight.Direction(day.AtDawn)} and {SurfaceLight.Direction(day.AtDusk)}");
        Assert.False(
            TimesOfDay.OneDirection(day.AtNoon, day.AtNight),
            $"R019: looked for a midnight lit from another side than noon; measured {TimesOfDay.DegreesApart(day.AtNoon, day.AtNight):0} degrees apart");
        float step = TimesOfDay.LargestStep(day.Minutes);
        Assert.True(step <= TimesOfDay.MostStep, $"R019: looked for a light that changes by at most {TimesOfDay.MostStep} from one minute to the next; measured {step:0.000}");
    }

    // More than a right angle apart along the ground.
    private static bool OtherSides(in FrameLighting dawn, in FrameLighting dusk) =>
        Vector2.Dot(SurfaceLight.Direction(dawn).Xz, SurfaceLight.Direction(dusk).Xz) < 0f;
}
