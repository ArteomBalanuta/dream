using Dream.Simulation.Content;
using Dream.Tests.Acceptance.NewSkills.Support.Poses;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

using Figure = Dream.Tests.Acceptance.NewSkills.Support.Poses.Figure;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R026_MultishotWithoutABowIsThrownOrCastTests
{
    [NewSkillsAcceptanceFact("R026")]
    public void WithoutABowTheClipIsAnotherAndNoArrowFlies()
    {
        Figure.Proven("R026");
        Flight arrow = new(6f, new(0.4f, 0.35f, 0.25f));
        Assert.False(arrow.LooksUnlike(arrow), "R026: the measure tells a flight from itself");
        Assert.True(new Flight(1.2f, arrow.Tint).LooksUnlike(arrow), "R026: the measure takes a ball for an arrow");
        Assert.True(new Flight(6f, new(0.25f, 0.3f, 0.45f)).LooksUnlike(arrow), "R026: the measure does not see another colour");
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
        Assert.True(volley.Sword.LooksUnlike(volley.Bow),
            $"R026: what flies with a sword looks as what flies with a bow does: {volley.Sword.Elongation:0.0} and {volley.Bow.Elongation:0.0} times longer than wide, "
            + $"colour shares {volley.Sword.Tint} and {volley.Bow.Tint}: an arrow flies without a bow");
    }
}
