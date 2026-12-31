using Xunit;

namespace Dream.Tests.Acceptance.Motion.Gaits;

// Section 6.3: strafing and moving backward have clips at walking (.64) and running (1.72) speed. What is compared is
// the drawn cycle, whatever its starting point and rate: one clip played faster is not a second clip. The clip names of
// the report are only printed.
public sealed class StrafeClipTests
{
    private const float Walk = .64f, Run = 1.72f;
    private const float Forward = 0f, Left = 90f, Right = -90f, Back = 180f;

    private sealed record Gait(string Name, Cycle Cycle);

    private static Gait Of(MotionStage stage, float speed, float degrees)
    {
        Walker walker = new();
        // Each gait is a new actor, so nothing is blended over from the one before.
        walker.Facts = walker.Facts with { Identity = $"{speed} {degrees}", Discontinuity = true };
        walker.Move(speed, degrees);
        walker.Run(stage, 1f, Cycle.Seconds);
        List<Figure> frames = walker.Run(stage, 4f, Cycle.Seconds);
        string name = $"{speed} units/s at {degrees} degrees (clip '{frames[^1].Report.Clip}')";
        Cycle? cycle = Cycle.Of(frames);
        Assert.True(cycle is not null, $"{name}: the pose repeats no cycle in which the feet move");
        return new Gait(name, cycle!);
    }

    private static void Distinct(Gait gait, Gait other, bool backwards = false)
    {
        float apart = gait.Cycle.Apart(backwards ? other.Cycle.Reversed() : other.Cycle);
        Assert.True(apart >= Figure.Visible, $"{gait.Name} draws the same cycle as {other.Name}"
            + $"{(backwards ? " played backwards" : "")}: {apart / Figure.Pixel:0.0} px apart, at least 2 px wanted");
    }

    private static void StrafesHaveTheirClips()
    {
        MotionStage stage = MotionStage.Open();
        foreach (float side in new[] { Left, Right })
        {
            Gait walk = Of(stage, Walk, side), run = Of(stage, Run, side);
            Distinct(walk, run);
            Distinct(walk, Of(stage, Walk, Forward));
            Distinct(run, Of(stage, Run, Forward));
        }

        foreach (float speed in new[] { Walk, Run }) Distinct(Of(stage, speed, Left), Of(stage, speed, Right));
    }

    private static void BackpedalHasItsClips()
    {
        MotionStage stage = MotionStage.Open();
        Gait walk = Of(stage, Walk, Back), run = Of(stage, Run, Back);
        Distinct(walk, run);
        foreach ((Gait back, float speed) in new[] { (walk, Walk), (run, Run) })
        {
            Gait forward = Of(stage, speed, Forward);
            Distinct(back, forward);
            Distinct(back, forward, backwards: true);
        }
    }

    [AcceptanceFact("R151")]
    public void R151_AStrafeHasAClipAtWalkingAndAtRunningSpeed() => StrafesHaveTheirClips();

    [AcceptanceFact("R152")]
    public void R152_ABackpedalHasAClipAtWalkingAndAtRunningSpeed() => BackpedalHasItsClips();

    // What all three readings of R153 share: these clips, and the limit at 4.0, which SlideTests holds.
    [AcceptanceFact("R153")]
    public void R153_StrafesAndBackpedalHaveWalkingAndRunningClips()
    {
        StrafesHaveTheirClips();
        BackpedalHasItsClips();
    }
}
