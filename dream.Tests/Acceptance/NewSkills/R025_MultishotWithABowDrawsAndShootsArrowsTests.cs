using Dream.Simulation.Content;
using Dream.Tests.Acceptance.NewSkills.Support.Poses;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

using Figure = Dream.Tests.Acceptance.NewSkills.Support.Poses.Figure;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R025_MultishotWithABowDrawsAndShootsArrowsTests
{
    // Own reading, lenient: an arrow is many times longer than thick, a ball of light is about as long as wide.
    private const float ArrowElongation = 2.5f;

    [NewSkillsAcceptanceFact("R025")]
    public void TheClipDrawsTheBowAndArrowsFly()
    {
        Figure.Proven("R025");
        System.Numerics.Vector3 apart = new(0.5f, 0f, 0f);
        Pose nocked = Figure.Standing with
        {
            LeftArm = Figure.Standing.LeftArm with { End = new(0.05f, 1.35f, 0.4f) },
            RightArm = Figure.Standing.RightArm with { End = new(-0.05f, 1.35f, 0.4f) }
        };
        Pose drawn = nocked with { RightArm = nocked.RightArm with { End = nocked.RightArm.End - apart } };
        Assert.True(Figure.Draws([nocked, drawn]), "R025: the measure refuses a draw");
        Assert.False(Figure.Draws([nocked, nocked]), "R025: the measure takes hands that stay together for a draw");
        Assert.False(Figure.Draws([Figure.Standing, Figure.Standing]), "R025: the measure takes standing for a draw");
        Assert.True(Shapes.Elongation([.. Enumerable.Range(0, 30).Select(x => new Vector2(x, x / 3))]) >= ArrowElongation,
            "R025: the measure refuses a thin line as an arrow");
        Assert.True(Shapes.Elongation([.. Enumerable.Range(0, 100).Select(i => new Vector2(i % 10, i / 10))]) < ArrowElongation,
            "R025: the measure takes a square for an arrow");

        SkillClips clips = new("R025");
        string visual = ContentCatalog.Shipped.Items.Single(item => item.Key == Volley.Bow).VisualId;
        string? kind = clips.KindOf(visual);
        Assert.True(kind != null, $"R025: the table gives {visual} no kind of weapon");
        string clip = clips.ClipFor("skill.multishot", kind!);
        Assert.True(Figure.Draws(clips.Poses(clip)),
            $"R025: in {clip}, the clip of Multishot for {kind}, the hands never come together and then part to 0.45 m as in a draw");

        Volley.Result volley = Volley.For("R025");
        Assert.True(volley.Bow.Elongation >= ArrowElongation,
            $"R025: what Multishot shoots from a bow is {volley.Bow.Elongation:0.0} times longer than wide, not {ArrowElongation} as an arrow is");
    }
}
