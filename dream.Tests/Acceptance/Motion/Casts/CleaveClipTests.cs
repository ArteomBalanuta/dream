using Xunit;

namespace Dream.Tests.Acceptance.Motion.Casts;

/// <summary>
/// Cleave's new full-body clip on the new skeleton: the drawn blade runs along the trail that was there before, and
/// the legs or the pelvis take part. Ticks, hit window and trail path themselves are held by CleaveTimelineTests.
/// </summary>
public sealed class CleaveClipTests
{
    private const string Sword = "held.weapon.sword";
    private const float Tick = 1f / 64f;

    // The swing's 30 ticks; frame i shows the cast i ticks old. The hit window is ticks 8 to 14.
    private static List<CastRun.Frame> Swing() =>
        CastRun.Of(Sword, null, "skill.cleave", 0f, 31 * Tick, frame: Tick, firstAge: 0f);

    [AcceptanceFact("R281")]
    public void R281_TheDrawnBladeFollowsTheTrailThroughTheHitWindow()
    {
        List<CastRun.Frame> frames = Swing();

        // Start, both thirds, middle and end of the window.
        foreach (int age in new[] { 8, 10, 11, 12, 14 })
        {
            string? off = CastMeasures.OffPath(frames[age].Cast, (age - 8) / 6f);
            Assert.True(off is null, $"Cleave at tick {age}: {off}; {CastRun.Clips(frames[age].Cast)}");
        }
    }

    [AcceptanceFact("R281")]
    public void R281_CleaveIsAFullBodySwing()
    {
        float most = Swing().Max(f => CastMeasures.LowerBodyApart(f.Cast, f.Without));
        Assert.True(most >= Figure.Visible,
            $"through Cleave the pelvis, knees and feet of a standing figure move at most {most / Figure.Pixel:F1} px "
            + "(2 px are visible)");
    }
}
