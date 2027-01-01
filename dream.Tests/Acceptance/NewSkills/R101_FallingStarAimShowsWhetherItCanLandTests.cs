using Dream.Rendering.SkillContracts;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Aiming;
using Dream.Tests.Utilities;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

// R101: while the player aims Falling Star, the ground shows whether it can land there.
[Collection(RenderThreadAffinityCollection.Name)]
public class R101_FallingStarAimShowsWhetherItCanLandTests
{
    private const string Id = "R101";

    [NewSkillsAcceptanceFact(Id)]
    public void TheAimSaysFreeMovedAndBlockedAndTheServerDoesTheSame()
    {
        MarkMeasure.ProveOnExamples(Id);
        Aimed free = Check("a star on a free place", accepted: true, AimVerdict.Possible);

        // D-08: the point is moved to the farthest place in range; the aim may call that possible or shortened.
        Aimed far = Check("a star beyond the range", accepted: true, AimVerdict.Possible, AimVerdict.Shortened);
        float range = far.Start.X - far.Pointed.X - AimRun.BeyondRange;
        AimChecks.Names(Id, far, "a star beyond the range", far.Start - new Vector3(range, 0f, 0f));
        Assert.True(far.Struck.Count == 1, $"{Id}: the star beyond the range did not fall on the farthest place in range: {far.Struck.Count} enemies hit, one stood there");

        // D-18: something solid above the place, or a wall between the eyes and the place.
        Check("a star under a roof", accepted: false, AimVerdict.Blocked);
        Aimed walled = Check("a star behind a wall", accepted: false, AimVerdict.Blocked);

        Assert.True(MarkMeasure.Differ(free.AtPlace, walled.AtPlace),
            $"{Id}: the mark looks the same when blocked: {free.AtPlace} on a free place, {walled.AtPlace} behind a wall");
    }

    private static Aimed Check(string what, bool accepted, params AimVerdict[] verdicts)
    {
        Aimed aimed = AimRun.Part<Aimed>(Id, what);
        AimChecks.Says(Id, aimed, what, verdicts);
        AimChecks.Draws(Id, what, aimed.AtPlace, aimed.BesidePlace);
        AimChecks.ServerAgrees(Id, aimed, what, accepted);
        return aimed;
    }
}
