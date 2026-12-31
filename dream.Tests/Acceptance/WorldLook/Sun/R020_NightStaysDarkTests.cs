using Dream.Rendering.Lighting;
using Dream.Tests.Support;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Sun;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R020_NightStaysDarkTests
{
    // Own reading of "dark", lenient: the ground at midnight gets about a third of the light it gets at noon at most.
    private const float MostOfNoon = 0.35f;

    // The strength of the night at the base (7257adee), as the scene gives it at midnight: the light of the moon on flat
    // ground, the brightness of the two ambient colours, the floor of actors and the scale of their ambient. Flat ground, not
    // one wall, so that a moon from another side does not count as a brighter night, and a lower moon may be stronger as long
    // as the ground gets no more light from it. The moon's value is its brightness at the base, 0.0463, times the sine of
    // its height there, 60 degrees.
    private static readonly float[] BaseNight = [0.0401f, 0.0241f, 0.0073f, 0.0245f, 1.5f];

    // Rounding of the pinned values.
    private const float Slack = 1.02f;

    [WorldLookFact("R020")]
    public void Midnight_Is_Far_Darker_Than_Noon_And_Not_Brighter_Than_It_Was()
    {
        SunDay day = SunDay.For("R020");
        float noon = Ground(day.AtNoon);
        float night = Ground(day.AtNight);
        float[] strength = Strength(day.AtNight);

        Assert.False(Dark(noon * 0.5f, noon), "R020: the measure accepts a night half as bright as noon");
        for (int i = 0; i < BaseNight.Length; i++)
        {
            float[] brighter = [.. BaseNight];
            brighter[i] *= 1.5f;
            Assert.False(NotBrighter(brighter), $"R020: the measure accepts a night with value {i} half as strong again");
        }

        Assert.True(Dark(night, noon), $"R020: looked for midnight ground light at most {MostOfNoon} of noon's; measured {night:0.000} against {noon:0.000}");
        Assert.True(
            NotBrighter(strength),
            $"R020: looked for a night no brighter than {string.Join(", ", BaseNight)} (moon on flat ground, sky, ground, actor floor, actor ambient scale); "
            + $"measured {string.Join(", ", strength.Select(v => v.ToString("0.0000")))}");
    }

    private static bool Dark(float night, float noon) => night <= MostOfNoon * noon;

    private static bool NotBrighter(float[] night) => night.Zip(BaseNight).All(pair => pair.First <= pair.Second * Slack);

    private static float Ground(in FrameLighting light) => SurfaceLight.Luma(SurfaceLight.World(light, Vector3.UnitY));

    private static float[] Strength(in FrameLighting light) =>
    [
        // MoonDirection points towards the moon: its Y is the sine of the moon's height above the horizon.
        light.MoonDirection.W * MathF.Max(light.MoonDirection.Y, 0f) * SurfaceLight.Luma(light.MoonColor.Xyz) * light.Params.X,
        SurfaceLight.Luma(light.AmbientSky.Xyz) * light.Params.X,
        SurfaceLight.Luma(light.AmbientGround.Xyz) * light.Params.X,
        light.Params.Y * light.Params.X,
        light.Params.Z,
    ];
}
