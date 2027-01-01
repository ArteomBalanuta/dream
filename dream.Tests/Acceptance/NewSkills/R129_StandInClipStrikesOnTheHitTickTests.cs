using Dream.Tests.Acceptance.NewSkills.Support.Order;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

using Motion = Dream.Tests.Acceptance.NewSkills.Support.Order.Motion;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R129_StandInClipStrikesOnTheHitTickTests
{
    [NewSkillsAcceptanceFact("R129")]
    public void FastestMovementOfTheFigureFallsOnAStrike()
    {
        // A made-up cast from tick 100 with its strike at 10: a fast frame there counts, a cut or a late one does not.
        Motion[] good = [new(105, 0.1f, false), new(110, 0.4f, false), new(130, 0.9f, true)];
        Assert.True(Strike.OnAStrike((long)Strike.Fastest(good).Tick - 100, [10]), "R129: the measure does not accept a strike on its tick");
        Motion[] late = [new(110, 0.1f, false), new(118, 0.4f, false)];
        Assert.False(Strike.OnAStrike((long)Strike.Fastest(late).Tick - 100, [10]), "R129: the measure accepts a strike 8 ticks late");

        List<string> failed = [];
        foreach (OwnCast cast in CastRun.ByKey("R129").Own)
        {
            if (cast.Start == 0)
            {
                failed.Add($"{cast.Row.DisplayName} was not cast by its key (no cooldown began)");
                continue;
            }

            Motion fastest = Strike.Fastest(cast.Frames.Where(f => f.Tick >= cast.Start));
            long age = (long)fastest.Tick - (long)cast.Start;
            List<int> ticks = Strike.Ticks(cast.Row);
            if (!Strike.Moves(fastest.Distance, cast.Idle))
            {
                failed.Add($"{cast.Row.DisplayName}: the figure did not move");
            }
            else if (!Strike.OnAStrike(age, ticks))
            {
                failed.Add($"{cast.Row.DisplayName}: the fastest movement is {age} ticks after the start, its strikes are at {string.Join(',', ticks)}");
            }
        }

        Assert.True(failed.Count == 0, $"R129: {string.Join("; ", failed)}");
    }
}
