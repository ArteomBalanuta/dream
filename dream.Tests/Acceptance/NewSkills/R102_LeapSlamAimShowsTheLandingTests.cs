using Dream.Rendering.SkillContracts;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Aiming;
using Dream.Tests.Utilities;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

// R102: while the player aims Leap Slam, the ground shows where the player will land.
[Collection(RenderThreadAffinityCollection.Name)]
public class R102_LeapSlamAimShowsTheLandingTests
{
    private const string Id = "R102";

    [NewSkillsAcceptanceFact(Id)]
    public void TheMarkLiesWhereTheLeapComesDown()
    {
        MarkMeasure.ProveOnExamples(Id);
        Check("a leap to a free place");

        // D-17: with something in the way the leap ends before it, and the mark shows that place.
        Aimed walled = Check("a leap with a wall in the way");
        Assert.True((walled.Landed - walled.Pointed).Xz.Length > 1.5f,
            $"{Id}: the leap with a wall in the way came down at {walled.Landed}, by the cursor at {walled.Pointed} beyond the wall");
    }

    private static Aimed Check(string what)
    {
        Aimed aimed = AimRun.Part<Aimed>(Id, what);
        AimChecks.Says(Id, aimed, what, AimVerdict.Possible, AimVerdict.Shortened);
        AimChecks.ServerAgrees(Id, aimed, what, accepted: true);
        AimChecks.Names(Id, aimed, what, aimed.Landed);
        AimChecks.Draws(Id, what, aimed.AtPlace, aimed.BesidePlace);
        return aimed;
    }
}
