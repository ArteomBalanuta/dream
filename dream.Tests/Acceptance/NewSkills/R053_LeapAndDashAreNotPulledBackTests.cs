using Dream.Client.Replication;
using Dream.Tests.Acceptance.NewSkills.Support.Prediction;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

// R053: in normal play the caster is not pulled back during or after a predicted leap or dash, with 0, 60 and 120 ms of
// delay (0, 2 and 4 ticks each way).
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R053_LeapAndDashAreNotPulledBackTests
{
    // What the client leaves uncorrected at the base.
    private const float Bar = ClientPredictionReconciler.DefaultDeadbandDistance;

    // A leap or dash of 5 m along the aim has gone at least this far. Own reading.
    private const float Way = 3f;

    [NewSkillsAcceptanceFact("R053")]
    public void Leap_and_dash_never_pull_the_casters_body_back()
    {
        Vector3 start = Vector3.Zero;
        Assert.True(Measures.PulledBack(Measures.Line(0f, 1f, 2.5f, 4f, 5f, 5f), start) <= Bar, "R053: the measure refuses a smooth way");
        Assert.True(Measures.PulledBack(Measures.Line(0f, 2f, 4f, 3.7f, 5f), start) > Bar, "R053: the measure lets a snap back pass");
        Assert.True(Measures.PulledBack(Measures.Line(0f, 2f, 5f, 4.96f, 4.92f, 4.88f, 4.84f, 4.8f), start) > Bar,
            "R053: the measure lets a correction blended over frames pass");

        StageRuns runs = StageRuns.Delayed("R053");
        List<string> wrong = [];
        foreach (Cast cast in runs.Casts)
        {
            float went = Measures.Flat(cast.Own[^1], cast.From);
            if (went < Way)
            {
                wrong.Add($"{cast.Skill} with {cast.TicksEachWay} ticks each way: nothing to judge, the body went {went:0.00} m "
                    + (cast.Accepted ? "although the server accepted the cast" : "as the server accepted no cast"));
            }
            else if (Measures.PulledBack(cast.Own, cast.From) is float back and > Bar)
            {
                wrong.Add($"{cast.Skill} with {cast.TicksEachWay} ticks each way: the body was pulled back {back:0.00} m");
            }
        }

        Assert.True(wrong.Count == 0, $"R053: the caster is pulled back or does not travel: {string.Join("; ", wrong)}");
    }
}
