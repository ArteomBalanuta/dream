using Dream.Tests.Acceptance.NewSkills.Support.Poses;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

using Figure = Dream.Tests.Acceptance.NewSkills.Support.Poses.Figure;

public sealed class R074_SkillsLookRightWithEveryWeaponTests
{
    [NewSkillsAcceptanceFact("R074")]
    public void NoLimbBendsBackwardsAndNoWeaponGoesThroughBodyOrGround()
    {
        Figure.Proven("R074");
        SkillClips clips = new("R074");

        // The base ships daggers, blades, heavy weapons of one and two hands, spears, staves and bows.
        Assert.True(clips.WeaponKinds.Count >= 6, $"R074: the table knows only the weapon kinds {string.Join(", ", clips.WeaponKinds)}");
        Looks.Right("R074", clips, clips.WeaponKinds);
    }
}
