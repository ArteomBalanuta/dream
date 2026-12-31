using Dream.Rendering.Lighting;
using Dream.Tests.Support;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Sun;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R014_TorchDoesNotOutshineTheSunTests
{
    // Own reading of "arm's length": a metre along the ground, the far end of it, where the torch is weaker.
    private const float ArmsLength = 1f;

    // The body's position is this high above the ground it stands on at the base: a brazier's flame, one unit above the
    // ground, is at y = 2 beside a player at y = 1.5.
    private const float BodyAboveGround = 0.5f;

    [WorldLookFact("R014")]
    public void At_Noon_The_Held_Torch_Is_Weaker_Than_The_Sun_And_At_Midnight_Stronger_Than_The_Moon()
    {
        SunDay day = SunDay.For("R014");
        Assert.True(day.TorchAtNoon.Length == 1 && day.TorchAtMidnight.Length == 1,
            $"R014: looked for the one light of the held torch, found {day.TorchAtNoon.Length} at noon and {day.TorchAtMidnight.Length} at midnight");

        float sun = SurfaceLight.Luma(SurfaceLight.SunOnWorld(day.AtNoon, Vector3.UnitY));
        float moon = SurfaceLight.Luma(SurfaceLight.Moonlight(day.AtNight, Vector3.UnitY) * day.AtNight.Params.X);
        float byDay = OnTheGround(day.TorchAtNoon[0], day.Feet);
        float byNight = OnTheGround(day.TorchAtMidnight[0], day.Feet);

        Assert.True(Holds(torchByDay: 0.2f, sun: 0.7f, torchByNight: 1f, moon: 0.05f), "R014: the measure refuses a torch dimmed by day only");
        Assert.True(
            Holds(byDay, sun, byNight, moon),
            $"R014: looked for a held torch weaker on the ground at arm's length than the sun at noon and stronger than the moon at midnight; "
            + $"measured torch {byDay:0.000} against sun {sun:0.000}, and torch {byNight:0.000} against moon {moon:0.000}");
    }

    private static bool Holds(float torchByDay, float sun, float torchByNight, float moon) =>
        torchByDay < sun && torchByNight > moon;

    // The mean over the ground points on a circle around the holder.
    private static float OnTheGround(in PointLight torch, Vector3 body)
    {
        float sum = 0f;
        for (int i = 0; i < 8; i++)
        {
            float angle = i * MathF.Tau / 8f;
            Vector3 point = body + new Vector3(MathF.Cos(angle) * ArmsLength, -BodyAboveGround, MathF.Sin(angle) * ArmsLength);
            sum += SurfaceLight.Luma(SurfaceLight.FromPoint(torch, point, Vector3.UnitY));
        }

        return sum / 8f;
    }
}
