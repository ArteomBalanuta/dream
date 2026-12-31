using Dream.Tests.Acceptance.NewSkills.Support.Order;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

// Whether means of world-look are absent or present: each of the eight shows something, and the game reports no failure.
// The casts are a second client's, seen by the scene, so that the camera stands still.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R122_EffectsDoNotFailWithoutNewMeansTests
{
    [NewSkillsAcceptanceFact("R122")]
    public void EachSkillShowsAnEffectAndNothingFails()
    {
        Assert.True(Shows(120, 2, 0f, 100, 2, 0f), "R122: the measure does not accept new particles");
        Assert.True(Shows(100, 2, 0.035f, 100, 2, 0f), "R122: the measure does not accept a changed picture");
        Assert.False(Shows(103, 2, 0.012f, 100, 2, 0f), "R122: the measure accepts what the scene does by itself");

        CastRun run = CastRun.BySecondClient("R122");
        List<string> failed = [];
        foreach (SeenCast cast in run.Seen)
        {
            if (!cast.Accepted)
            {
                failed.Add($"{cast.Row.DisplayName} was refused, so it showed nothing");
            }
            else if (!Shows(cast.Instances, cast.Lights, cast.Changed, cast.RestInstances, cast.RestLights, cast.RestChanged))
            {
                failed.Add($"{cast.Row.DisplayName} showed no effect (particles {cast.Instances} at rest {cast.RestInstances}, lights "
                    + $"{cast.Lights} at rest {cast.RestLights}, changed picture {cast.Changed:P2} at rest {cast.RestChanged:P2})");
            }
        }

        failed.AddRange(run.Failures.Select(line => $"the game reported: {line}"));
        Assert.True(failed.Count == 0, $"R122: {string.Join("; ", failed)}");
    }

    // More light than at rest, more than 8 particles over it, or 2% more of the picture changed away from the figures. Own
    // reading, from casts the server refused at the base (at most 3 particles and 1.2% over rest) and a Cleave there
    // (25 particles, 3.4%).
    private static bool Shows(int instances, int lights, float changed, int restInstances, int restLights, float restChanged) =>
        instances > restInstances + 8 || lights > restLights || changed > restChanged + 0.02f;
}
