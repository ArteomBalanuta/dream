using Dream.Rendering.SkillContracts;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Aiming;
using Dream.Tests.Utilities;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

// R103: while the player aims Leap Slam, the ground shows whether the player can land there.
[Collection(RenderThreadAffinityCollection.Name)]
public class R103_LeapSlamAimShowsWhetherItCanLandTests
{
    private const string Id = "R103";

    [NewSkillsAcceptanceFact(Id)]
    public void TheAimSaysFreeShortenedAndBlockedAndTheServerDoesTheSame()
    {
        MarkMeasure.ProveOnExamples(Id);
        Aimed free = Check("a leap to a free place", accepted: true, AimVerdict.Possible);
        Check("a leap with a wall in the way", accepted: true, AimVerdict.Shortened);

        // D-17: nobody can stand on a pillar higher than a leap rises.
        Aimed blocked = Check("a leap onto a pillar", accepted: false, AimVerdict.Blocked);

        Assert.True(MarkMeasure.Differ(free.AtPlace, blocked.AtPlace),
            $"{Id}: the mark looks the same when blocked: {free.AtPlace} on a free place, {blocked.AtPlace} on a pillar");
    }

    private static Aimed Check(string what, bool accepted, AimVerdict verdict)
    {
        Aimed aimed = AimRun.Part<Aimed>(Id, what);
        AimChecks.Says(Id, aimed, what, verdict);
        AimChecks.Draws(Id, what, aimed.AtPlace, aimed.BesidePlace);
        AimChecks.ServerAgrees(Id, aimed, what, accepted);
        return aimed;
    }
}
