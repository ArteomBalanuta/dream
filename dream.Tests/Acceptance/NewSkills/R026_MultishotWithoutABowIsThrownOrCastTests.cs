using Dream.Simulation.Content;
using Dream.Tests.Acceptance.NewSkills.Support.Poses;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R026_MultishotWithoutABowIsThrownOrCastTests
{
    // Own reading, lenient: what flies without a bow is clearly less of a shaft than what the bow shoots.
    private const float ShareOfAnArrow = 0.75f;

    [NewSkillsAcceptanceFact("R026")]
    public void WithoutABowTheClipIsAnotherAndNoArrowFlies()
    {
        Figure.Proven("R026");
        Assert.False(Figure.Differs([Figure.Standing], [Figure.Standing]), "R026: the measure tells two equal poses apart");
        Pose raised = Figure.Standing with { RightArm = Figure.Standing.RightArm with { End = new(-0.3f, 1.7f, 0.1f) } };
        Assert.True(Figure.Differs([Figure.Standing], [raised]), "R026: the measure does not tell a raised hand from a hanging one");

        SkillClips clips = new("R026");
        string KindOf(string item)
        {
            string visual = ContentCatalog.Shipped.Items.Single(i => i.Key == item).VisualId;
            string? kind = clips.KindOf(visual);
            Assert.True(kind != null, $"R026: the table gives {visual} no kind of weapon");
            return kind!;
        }

        string withBow = clips.ClipFor("skill.multishot", KindOf(Volley.Bow));
        string without = clips.ClipFor("skill.multishot", KindOf(Volley.Sword));
        Assert.True(withBow != without, $"R026: a sword plays {without} for Multishot, the same clip as a bow");
        Assert.True(Figure.Differs(clips.Poses(withBow), clips.Poses(without)), $"R026: {without} poses the arms as {withBow} does");

        Volley.Result volley = Volley.For("R026");
        Assert.True(volley.Sword < volley.Bow * ShareOfAnArrow,
            $"R026: what flies with a sword is {volley.Sword:0.0} times longer than wide, with a bow {volley.Bow:0.0}: it looks like an arrow too");
    }
}
