using Dream.Tests.Acceptance.NewSkills.Support.Seen;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R066_OthersSeeTheRightClipTests
{
    [NewSkillsAcceptanceFact("R066")]
    public void AnOnlookerSeesEachOfTheEightWithItsOwnClipTowardPlusX() => Check("+x");

    [NewSkillsAcceptanceFact("R066")]
    public void AnOnlookerSeesEachOfTheEightWithItsOwnClipTowardMinusX() => Check("-x");

    [NewSkillsAcceptanceFact("R066")]
    public void AnOnlookerSeesEachOfTheEightWithItsOwnClipTowardPlusZ() => Check("+z");

    [NewSkillsAcceptanceFact("R066")]
    public void AnOnlookerSeesEachOfTheEightWithItsOwnClipTowardMinusZ() => Check("-z");

    [NewSkillsAcceptanceFact("R066")]
    public void TheMeasureRefusesAnotherClip()
    {
        Assert.False(SeenMeasures.IsClipOf("attack-melee-right", "skill.whirlwind", []), "R066: any swing counted as the clip of Whirlwind");
        Assert.False(SeenMeasures.IsClipOf("skill-ground-slam", "skill.leap-slam", []), "R066: the clip of Ground Slam counted for Leap Slam");
        Assert.True(SeenMeasures.IsClipOf("skill-whirlwind", "skill.whirlwind", []), "R066: a clip named after its skill did not count");
        Assert.True(SeenMeasures.IsClipOf("spin-2h", "skill.whirlwind", ["spin-2h"]), "R066: a clip the table names did not count");
    }

    private static void Check(string toward)
    {
        IReadOnlyList<CastSeen> casts = SeenRun.Casts("R066", toward);

        SeenRun.AssertAccepted("R066", casts);
        List<string> wrong = [];
        foreach (CastSeen cast in casts)
        {
            IReadOnlyCollection<string> row = SeenFigure.TableNames(cast.Skill);
            if (cast.FromStanding <= SeenMeasures.SamePose)
            {
                wrong.Add($"{cast}: the figure stayed standing");
            }
            else if (!cast.Clips.Any(clip => SeenMeasures.IsClipOf(clip, cast.Skill, row)))
            {
                wrong.Add($"{cast}: played {string.Join("/", cast.Clips)}, the table names {(row.Count == 0 ? "none" : string.Join("/", row))}");
            }
        }

        Assert.True(wrong.Count == 0, $"R066: not the right clip: {string.Join("; ", wrong)}");
    }
}
