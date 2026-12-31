using Dream.Tests.Support;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Hits;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R060_MarksDifferByKindOfTargetTests
{
    [WorldLookFact("R060")]
    public void The_Marks_On_A_Wolf_And_On_A_Skeleton_Differ_In_Picture_Or_Colour()
    {
        Mark red = new(80, 0, [], new Vector3(0.25f, 0.05f, 0.04f));
        Mark pale = new(80, 0, [], new Vector3(0.30f, 0.28f, 0.22f));
        Assert.True(Differ(red, pale), "R060: the measure does not tell a made-up red mark from a bone-coloured one");
        Assert.True(Differ(new Mark(0, 0, ["blood"], null), new Mark(0, 0, ["chips"], null)),
            "R060: the measure does not tell two made-up billboards apart");
        Assert.False(Differ(red, red), "R060: the measure takes one mark for two different ones");

        HitRun run = HitRun.For("R060");
        Mark wolf = run.Hit.Mark;
        Mark skeleton = run.Bone.Mark;
        Assert.True(wolf.Seen && skeleton.Seen,
            $"R060: looked for a mark 3 s after a hit on each; wolf {wolf.Pixels} changed pixels ({wolf.Noise} without a hit) and {wolf.Billboards.Count} billboards, skeleton {skeleton.Pixels} ({skeleton.Noise}) and {skeleton.Billboards.Count}");
        Assert.True(Differ(wolf, skeleton),
            $"R060: looked for different marks on flesh and bone; wolf {Say(wolf)}, skeleton {Say(skeleton)}");
    }

    // Different billboards, or ground beside the body coloured differently: in hue by 0.04 of the sum of the channels,
    // or in brightness by half (the two are looked at at different ages, so a fade alone must not count). Own reading of "differ in picture or colour".
    private static bool Differ(Mark one, Mark other)
    {
        if (!one.Billboards.SequenceEqual(other.Billboards))
        {
            return true;
        }

        if (one.Colour is not { } a || other.Colour is not { } b)
        {
            return false;
        }

        Vector3 hue = (a / MathF.Max(a.X + a.Y + a.Z, 1e-3f)) - (b / MathF.Max(b.X + b.Y + b.Z, 1e-3f));
        float bright = Shot.Luma(a) / MathF.Max(Shot.Luma(b), 1e-3f);
        return hue.Length > 0.04f || bright > 1.5f || bright < 0.67f;
    }

    private static string Say(Mark mark) => $"[{string.Join(", ", mark.Billboards)}] colour {mark.Colour?.ToString() ?? "none on the ground"}";
}
