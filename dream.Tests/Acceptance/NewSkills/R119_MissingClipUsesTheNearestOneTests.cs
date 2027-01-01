using Dream.Tests.Acceptance.NewSkills.Support.Order;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

// Holds before and after the clips exist: a skill never leaves the figure standing. Which existing clip is nearest is left
// to the eye.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R119_MissingClipUsesTheNearestOneTests
{
    [NewSkillsAcceptanceFact("R119")]
    public void FigureMovesForEachOfTheEight()
    {
        Assert.True(Strike.Moves(0.3f, 0.005f), "R119: the measure does not accept a swing");
        Assert.False(Strike.Moves(0.006f, 0.005f), "R119: the measure accepts a standing figure");

        List<string> failed = [];
        foreach (OwnCast cast in CastRun.ByKey("R119").Own)
        {
            if (cast.Start == 0)
            {
                failed.Add($"{cast.Row.DisplayName} was not cast by its key (no cooldown began)");
                continue;
            }

            float peak = Strike.Fastest(cast.Frames.Where(f => f.Tick >= cast.Start)).Distance;
            if (!Strike.Moves(peak, cast.Idle))
            {
                failed.Add($"{cast.Row.DisplayName}: the figure moved {peak:F3} m in its fastest frame, standing {cast.Idle:F3} m");
            }
        }

        Assert.True(failed.Count == 0, $"R119: {string.Join("; ", failed)}");
    }
}
