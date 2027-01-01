using Dream.Tests.Acceptance.NewSkills.Support.Prediction;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

// R052: the caster's own client predicts a leap or dash, so that it starts at once. With 0, 60 and 120 ms of delay
// (0, 2 and 4 ticks each way) the scene's own body begins to move about as soon as without delay.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R052_LeapAndDashStartAtOnceTests
{
    [NewSkillsAcceptanceFact("R052")]
    public void Leap_and_dash_move_the_casters_body_without_waiting_for_the_server()
    {
        // A predicted start passes; one that waits the 4 or 8 ticks of a round trip does not.
        Assert.True(Measures.StartsAtOnce(delayed: 7, plain: 6), "R052: the measure refuses a predicted start");
        Assert.False(Measures.StartsAtOnce(delayed: 10, plain: 6), "R052: the measure lets a start wait for a round trip of 4 ticks");
        Assert.False(Measures.StartsAtOnce(delayed: -1, plain: 6), "R052: the measure lets a body that never moves pass");

        StageRuns runs = StageRuns.Delayed("R052");
        List<string> wrong = [];
        foreach (IGrouping<string, Cast> skill in runs.Casts.GroupBy(c => c.Skill))
        {
            int plain = Measures.FirstMove(skill.First().Own, skill.First().From);
            foreach (Cast cast in skill)
            {
                int first = Measures.FirstMove(cast.Own, cast.From);
                if (first < 0)
                {
                    wrong.Add($"{cast.Skill} with {cast.TicksEachWay} ticks each way: the body did not move in {cast.Own.Count} frames after the key "
                        + (cast.Accepted ? "although the server accepted the cast" : "and the server accepted no cast"));
                }
                else if (cast.TicksEachWay > 0 && !Measures.StartsAtOnce(first, plain))
                {
                    wrong.Add($"{cast.Skill} with {cast.TicksEachWay} ticks each way: the body moved first on frame {first} after the key, "
                        + $"on frame {plain} without delay");
                }
            }
        }

        Assert.True(wrong.Count == 0, $"R052: a leap or dash does not start at once: {string.Join("; ", wrong)}");
    }
}
