using Dream.Rendering.Lighting;
using Dream.Tests.Support;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Sun;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R018_EachTimeOfDayHasItsColourTests
{
    [WorldLookFact("R018")]
    public void Dawn_Noon_Dusk_And_Night_Differ_And_The_Colour_Changes_Without_A_Jump()
    {
        SunDay day = SunDay.For("R018");

        FrameLighting noon = SurfaceLight.Example(Vector3.UnitY, 1f);
        FrameLighting night = SurfaceLight.Example(Vector3.UnitY, 0f, ambient: 0.02f);
        Assert.True(TimesOfDay.Alike([noon, noon, noon, night]).Count > 0, "R018: the measure accepts three times of day with one light");
        FrameLighting red = SurfaceLight.Example(Vector3.UnitY, 1f, sunColor: new Vector3(1f, 0.5f, 0.2f));
        FrameLighting blue = SurfaceLight.Example(Vector3.UnitY, 1f, sunColor: new Vector3(0.3f, 0.5f, 1f));
        Assert.True(TimesOfDay.Alike([noon, red, blue, SurfaceLight.Example(Vector3.UnitY, 1f, sunColor: new Vector3(0.4f, 1f, 0.4f))]).Count == 0,
            "R018: the measure refuses four colours of light");
        Assert.True(TimesOfDay.LargestStep([noon, night]) > TimesOfDay.MostStep, "R018: the measure accepts a day that jumps from noon to night");

        List<string> alike = TimesOfDay.Alike([day.AtDawn, day.AtNoon, day.AtDusk, day.AtNight]);
        Assert.True(alike.Count == 0, $"R018: looked for a light of its own at dawn, noon, dusk and night; measured {string.Join("; ", alike)}");
        float step = TimesOfDay.LargestStep(day.Minutes);
        Assert.True(step <= TimesOfDay.MostStep, $"R018: looked for a light that changes by at most {TimesOfDay.MostStep} from one minute to the next; measured {step:0.000}");
    }
}
