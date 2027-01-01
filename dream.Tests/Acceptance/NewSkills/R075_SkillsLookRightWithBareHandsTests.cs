using Dream.Tests.Acceptance.NewSkills.Support.Poses;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

using Figure = Dream.Tests.Acceptance.NewSkills.Support.Poses.Figure;

public sealed class R075_SkillsLookRightWithBareHandsTests
{
    [NewSkillsAcceptanceFact("R075")]
    public void NoLimbBendsBackwardsAndNoHandGoesThroughBodyOrGround()
    {
        Figure.Proven("R075");
        SkillClips clips = new("R075");
        Assert.True(clips.Kinds.Contains("unarmed"), "R075: the table knows no bare hands (kind unarmed)");
        Looks.Right("R075", clips, ["unarmed"]);
    }
}
