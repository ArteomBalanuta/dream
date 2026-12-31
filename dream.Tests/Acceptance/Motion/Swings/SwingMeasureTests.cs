using Dream.Rendering.Contracts;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.Motion.Swings;

// The measures on made-up frames: a good example passes and a bad one is seen.
public sealed class SwingMeasureTests
{
    private static List<Vector3> Along(params float[] x) => [.. x.Select(v => new Vector3(v, 0f, 0f))];

    // The rest pose with one joint and what hangs on its socket shifted by model units.
    private static Figure Shifted(string joint, float x)
    {
        Figure rest = Figure.Rest();
        rest.Joints[Figure.Index(joint)] *= Matrix4.CreateTranslation(x, 0f, 0f);
        return rest;
    }

    [Fact]
    public void JointsApartAreSeenAndEqualRunsAreNot()
    {
        Figure[] rest = [Figure.Rest(), Figure.Rest()];
        Assert.Equal(0f, SwingMeasures.Apart(rest, rest, SwingMeasures.Arms));
        Figure[] raised = [Figure.Rest(), Shifted(HumanJoints.HandR, .06f)];
        Assert.True(SwingMeasures.Apart(rest, raised, SwingMeasures.Arms) > Figure.Visible);
        Assert.Equal(0f, SwingMeasures.Apart(rest, raised, SwingMeasures.Legs));
    }

    [Fact]
    public void OnlyAMovingJointMoves()
    {
        Assert.Equal(0f, SwingMeasures.Moves([Figure.Rest(), Figure.Rest()], SwingMeasures.Legs));
        Figure[] stepping = [Figure.Rest(), Shifted(HumanJoints.FootL, .1f)];
        Assert.True(SwingMeasures.Moves(stepping, SwingMeasures.Legs) > Figure.Visible);
    }

    [Fact]
    public void ASwingGoesBackStrikesAndRunsOn()
    {
        var swing = SwingMeasures.Strike(Along(0f, -.1f, -.2f, .2f, .3f));
        Assert.Equal(3, swing.Peak);
        Assert.Equal(.2f, swing.Back, 3);
        Assert.Equal(.1f, swing.Past, 3);
    }

    [Fact]
    public void ASwingWithoutWindUpGoesNotBack() => Assert.Equal(0f, SwingMeasures.Strike(Along(0f, .4f, .5f)).Back);

    [Fact]
    public void ASwingThatStopsDeadRunsNotOn() => Assert.Equal(0f, SwingMeasures.Strike(Along(0f, -.2f, .2f, .1f)).Past);

    [Fact]
    public void AStillHandHasNoStrike() => Assert.Equal(0f, SwingMeasures.Strike(Along(0f, 0f, 0f)).Step);

    [Fact]
    public void PathsDifferByShapeAndNotByStanceOrTiming()
    {
        List<Vector3> one = Along(0f, .1f, .2f, .3f);
        Assert.Equal(0f, SwingMeasures.PathsDiffer(one, Along(1f, 1.1f, 1.1f, 1.2f, 1.3f)), 3);
        Assert.Equal(.3f, SwingMeasures.PathsDiffer(one, Along(0f, -.1f, -.2f, -.3f)), 3);
    }

    [Fact]
    public void TravelIsTheLongestStepAndTheWholeWay()
    {
        var (step, way) = SwingMeasures.Travel(Along(0f, .2f, .1f));
        Assert.Equal(.2f, step, 3);
        Assert.Equal(.3f, way, 3);
    }

    [Fact]
    public void TheGripIsTakenAgainstTheBody()
    {
        Figure moved = Figure.Rest() with { Model = Figure.Rest().Model * Matrix4.CreateTranslation(0f, 0f, 3f) };
        Assert.Equal(0f, SwingMeasures.PathsDiffer(SwingMeasures.Hand([Figure.Rest(), moved], left: false), Along(0f)), 3);
    }

    [Fact]
    public void OnlyAttackClipsAreNamed()
    {
        Figure With(string clip, string? upper) => Figure.Rest() with { Report = new(clip, 0f, 1f, upper, 0f, 0f) };
        Assert.Equal(["attack-bow"], SwingMeasures.Attacks([With("idle", null), With("idle", "attack-bow"), With("cast-bolt", null)]));
    }
}
