using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Mist;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R025_EdgeSmokeIsNotTheLoudestThingTests
{
    // Bar: the requirements' table, "neither brighter nor more colourful than the brightest lit ground". Both are read
    // over 8x8 blocks. This test's reading, lenient: the smoke's 95th percentile against the ground's 98th, so a single
    // ember of the smoke and a single spark on the ground do not decide. Colourful is the spread of the channels.
    private const float SmokeShare = 0.95f;
    private const float GroundShare = 0.98f;

    [WorldLookFact("R025")]
    public void The_Smoke_Beyond_The_Edge_Is_Not_Brighter_Or_More_Colourful_Than_The_Lit_Ground()
    {
        List<Vector3> ground = [.. Enumerable.Repeat(new Vector3(0.35f, 0.3f, 0.15f), 100)];
        Assert.True(Quiet(Enumerable.Repeat(new Vector3(0.08f, 0.06f, 0.1f), 100).ToList(), ground),
            "R025: the measure refuses a dim smoke");
        Assert.False(Quiet(Enumerable.Repeat(new Vector3(0.6f, 0.4f, 0.7f), 100).ToList(), ground),
            "R025: the measure accepts a smoke brighter than the ground");
        Assert.False(Quiet(Enumerable.Repeat(new Vector3(0.3f, 0.02f, 0.4f), 100).ToList(), ground),
            "R025: the measure accepts a smoke more colourful than the ground");

        foreach (MistLooks.EdgeView view in MistLooks.Edge("R025"))
        {
            Assert.True(view.Smoke.Count >= 50 && view.Ground.Count >= 50,
                $"R025: looked for smoke beyond the edge and lit ground at {view.Hour} h; measured {view.Smoke.Count} blocks of smoke and {view.Ground.Count} of ground");
            Assert.True(Quiet(view.Smoke, view.Ground),
                $"R025: looked at {view.Hour} h for smoke no brighter and no more colourful than the brightest lit ground; " +
                $"measured brightness {At(view.Smoke, Shot.Luma, SmokeShare):0.000} against {At(view.Ground, Shot.Luma, GroundShare):0.000}, " +
                $"colour {At(view.Smoke, Colour, SmokeShare):0.000} against {At(view.Ground, Colour, GroundShare):0.000}");
        }
    }

    private static bool Quiet(List<Vector3> smoke, List<Vector3> ground) =>
        At(smoke, Shot.Luma, SmokeShare) <= At(ground, Shot.Luma, GroundShare)
        && At(smoke, Colour, SmokeShare) <= At(ground, Colour, GroundShare);

    private static float Colour(Vector3 c) => MathF.Max(c.X, MathF.Max(c.Y, c.Z)) - MathF.Min(c.X, MathF.Min(c.Y, c.Z));

    private static float At(List<Vector3> blocks, Func<Vector3, float> measure, float share)
    {
        float[] sorted = [.. blocks.Select(measure).Order()];
        return sorted[(int)(share * (sorted.Length - 1))];
    }
}
