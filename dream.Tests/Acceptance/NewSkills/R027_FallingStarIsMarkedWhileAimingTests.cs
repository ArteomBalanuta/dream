using Dream.Rendering.SkillContracts;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Aiming;
using Dream.Tests.Utilities;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

// R027: while the player aims Falling Star, a mark on the ground shows where it will land, before the star falls.
[Collection(RenderThreadAffinityCollection.Name)]
public class R027_FallingStarIsMarkedWhileAimingTests
{
    private const string Id = "R027";

    [NewSkillsAcceptanceFact(Id)]
    public void WhileTheKeyIsHeld_AMarkLiesOnThePlaceTheStarWillHit()
    {
        MarkMeasure.ProveOnExamples(Id);
        const string What = "a star on a free place";
        Aimed aimed = AimRun.Part<Aimed>(Id, What);

        AimChecks.Says(Id, aimed, What, AimVerdict.Possible);
        AimChecks.Names(Id, aimed, What, aimed.Pointed);
        AimChecks.Draws(Id, What, aimed.AtPlace, aimed.BesidePlace);
        AimChecks.ServerAgrees(Id, aimed, What, accepted: true);
        // One enemy stood 2 m from the marked place and one 6 m from it; the content's radius lies between.
        Assert.True(aimed.Struck.Count == 1 && (aimed.Struck[0] - aimed.Pointed).Xz.Length < 3f,
            $"{Id}: the star did not fall on the marked place: of an enemy 2 m and one 6 m from it, those at [{string.Join(", ", aimed.Struck)}] were hit");
    }
}
