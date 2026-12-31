using Dream.Rendering.Contracts;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.Motion.GaitForm;

// The measures of the form of a gait on made-up frames: a good example passes and a bad one is seen.
public sealed class GaitMeasuresTests
{
    private const float Big = 1.5f * Figure.Visible;
    private const float Small = .5f * Figure.Visible;

    // Moves single joints of a drawn figure by a way in the world; what hangs below them stays.
    private static Figure Move(Figure figure, Vector3 way, params string[] joints)
    {
        foreach (string joint in joints) figure.Joints[Figure.Index(joint)] *= Matrix4.CreateTranslation(way / Figure.Scale);
        return figure;
    }

    private static Figure Lift(Figure figure, float height, params string[] joints) => Move(figure, Vector3.UnitY * height, joints);

    private static Figure InAir() => Lift(Figure.Rest(), .2f, HumanJoints.FootL, HumanJoints.ToeL);

    [Theory]
    [InlineData(Big, true)]
    [InlineData(Small, false)]
    public void AKneeThatComesUpInTheSwingIsSeen(float height, bool lifts)
    {
        Figure[] frames = [Figure.Rest(), Figure.Rest(), Figure.Rest(), Lift(InAir(), height, HumanJoints.ShinL)];

        Assert.Equal(lifts, GaitMeasures.KneeLift(frames, left: true) >= Figure.Visible);
    }

    [Fact]
    public void ALegThatOnlyRisesWithItsHipHasNoKneeLift()
    {
        Figure[] frames = [Figure.Rest(), Figure.Rest(), Lift(InAir(), Big, HumanJoints.ShinL, HumanJoints.ThighL)];

        Assert.Equal(0f, GaitMeasures.KneeLift(frames, left: true), 4);
    }

    [Theory]
    [InlineData(Big, true)]
    [InlineData(0f, false)]
    [InlineData(-Small, false)]
    public void TheHeelAheadOfTheToeAtContactIsSeen(float toe, bool heelFirst)
    {
        Figure[] frames = [InAir(), Lift(Figure.Rest(), toe, HumanJoints.ToeL)];
        // A toe below the heel would take the foot through the ground; the whole foot stands higher instead.
        if (toe < 0f) Lift(frames[1], -toe, HumanJoints.FootL, HumanJoints.ToeL);

        Assert.Equal(heelFirst, GaitMeasures.HeelFirst(frames, left: true) >= Figure.Visible);
    }

    [Theory]
    [InlineData(Big, true)]
    [InlineData(0f, false)]
    public void TheToeBelowTheHeelAtTheEndOfAStanceIsSeen(float heel, bool toeLast)
    {
        Figure[] frames = [Lift(Figure.Rest(), heel, HumanJoints.FootL), InAir()];

        Assert.Equal(toeLast, GaitMeasures.ToeLast(frames, left: true) >= Figure.Visible);
    }

    [Fact]
    public void AFootThatNeverLandsOrLeavesGivesNothing()
    {
        Figure[] frames = [Figure.Rest(), Figure.Rest()];

        Assert.True(float.IsNaN(GaitMeasures.HeelFirst(frames, left: true)));
        Assert.True(float.IsNaN(GaitMeasures.ToeLast(frames, left: true)));
        Assert.True(float.IsNaN(GaitMeasures.KneeLift(frames, left: true)));
    }

    [Theory]
    [InlineData(Big, true)]
    [InlineData(Small, false)]
    public void APelvisThatGoesSidewaysRisesOrRollsIsSeen(float way, bool moves)
    {
        Figure[] side = [Figure.Rest(), Move(Figure.Rest(), GaitMeasures.Left * way, HumanJoints.Pelvis)];
        Figure[] up = [Figure.Rest(), Lift(Figure.Rest(), way, HumanJoints.Pelvis)];
        Figure[] roll = [Figure.Rest(), Lift(Lift(Figure.Rest(), way, HumanJoints.ThighL), -way, HumanJoints.ThighR)];

        Assert.Equal(moves, GaitMeasures.PelvisSide(side) >= Figure.Visible);
        Assert.Equal(moves, GaitMeasures.PelvisHeight(up) >= Figure.Visible);
        Assert.Equal(moves, GaitMeasures.PelvisRoll(roll) >= Figure.Visible);
    }

    // One cycle: the left foot leads while `lead` is positive, and the left shoulder goes `turn` times `lead` forward.
    private static List<Figure> Strides(float turn) =>
        [.. Enumerable.Range(0, 40).Select(i =>
        {
            float lead = MathF.Sin(MathF.Tau * i / 40f);
            Figure figure = Move(Figure.Rest(), GaitMeasures.Forward * (.2f * lead), HumanJoints.FootL);
            Move(figure, GaitMeasures.Forward * (-.2f * lead), HumanJoints.FootR);
            Move(figure, GaitMeasures.Forward * (turn * lead), HumanJoints.UpperarmL);
            return Move(figure, GaitMeasures.Forward * (-turn * lead), HumanJoints.UpperarmR);
        })];

    [Theory]
    [InlineData(-2f * Figure.Visible, true)]
    [InlineData(-.5f * Figure.Visible, false)]
    [InlineData(0f, false)]
    [InlineData(2f * Figure.Visible, false)]
    public void ShouldersThatTurnAgainstTheLegsAreSeen(float turn, bool counter) =>
        Assert.Equal(counter, GaitMeasures.CounterTurn(Strides(turn)) >= Figure.Visible);

    // The left thigh turned as `degrees` says at times of one cycle of 1 s, in frames of 1/240 s.
    private static List<Figure> Turning(Func<float, float> degrees)
    {
        int thigh = Figure.Index(HumanJoints.ThighL);
        return [.. Enumerable.Range(0, 241).Select(i =>
        {
            Figure figure = Figure.Rest();
            Matrix4 turn = Matrix4.CreateRotationX(MathHelper.DegreesToRadians(degrees(i / 240f)));
            figure.Joints[thigh] = turn * figure.Joints[thigh];
            return figure;
        })];
    }

    // Straight lines through evenly spaced keys, the last one the first again. The keys lie between two frames.
    private static Func<float, float> Keys(params float[] keys) => time =>
    {
        float at = ((time + (1f / 480f)) % 1f) * keys.Length;
        int from = (int)at;
        return MathHelper.Lerp(keys[from % keys.Length], keys[(from + 1) % keys.Length], at - from);
    };

    private static float[] Wave(int keys) => [.. Enumerable.Range(0, keys).Select(i => 30f * MathF.Sin(MathF.Tau * i / keys))];

    private static float Corner(Func<float, float> degrees) => GaitMeasures.SharpestCorner(Turning(degrees), HumanJoints.ThighL);

    [Fact]
    public void CurvesHaveNoSharpCorner()
    {
        Assert.InRange(Corner(t => 30f * MathF.Sin(MathF.Tau * t)), 0f, .05f);
        Assert.InRange(Corner(Keys(Wave(32))), 0f, GaitMeasures.CornerLimit);
    }

    [Fact]
    public void ATriangleWaveOfFewKeysHasSharpCorners()
    {
        Assert.True(Corner(Keys(0f, 30f, 0f, -30f)) >= GaitMeasures.CornerLimit);
        Assert.True(Corner(Keys(0f, 45f, 10f, -20f, -5f)) >= GaitMeasures.CornerLimit);
    }

    [Fact]
    public void AJointThatStandsStillHasNoCurve()
    {
        Assert.True(float.IsNaN(Corner(_ => 0f)));
        Assert.Equal(0f, GaitMeasures.Swing(Turning(_ => 10f), HumanJoints.ThighL), 3);
        Assert.Equal(30f, GaitMeasures.Swing(Turning(t => 30f * MathF.Sin(MathF.Tau * t)), HumanJoints.ThighL), 1);
    }

    // The body goes toward `travel`; the left foot stands and goes against `stride` under it.
    private static List<Figure> Striding(Vector3 travel, Vector3 stride) =>
        [.. Enumerable.Range(0, 20).Select(i =>
        {
            Figure figure = Move(Figure.Rest(), stride * (-.01f * i), HumanJoints.FootL, HumanJoints.ToeL);
            return figure with { Model = figure.Model * Matrix4.CreateTranslation(travel * (.01f * i)) };
        })];

    [Fact]
    public void AStrideAlongTheTravelIsSeen()
    {
        Vector3 side = GaitMeasures.Left, ahead = GaitMeasures.Forward;

        Assert.InRange(GaitMeasures.StrideOffTravel(Striding(side, side), left: true, side), 0f, 1f);
        Assert.Equal(90f, GaitMeasures.StrideOffTravel(Striding(side, ahead), left: true, side), 1);
        Assert.Equal(180f, GaitMeasures.StrideOffTravel(Striding(side, -side), left: true, side), 1);
        Assert.True(float.IsNaN(GaitMeasures.StrideOffTravel(Striding(side, Vector3.Zero), left: true, side)));
    }

    [Theory]
    [InlineData(0f, true)]
    [InlineData(10f, true)]
    [InlineData(45f, false)]
    public void AChestThatTurnsFromTheFacingIsSeen(float degrees, bool keeps)
    {
        Figure figure = Figure.Rest();
        Matrix4 turn = Matrix4.CreateRotationY(MathHelper.DegreesToRadians(degrees));
        foreach (string joint in new[] { HumanJoints.UpperarmL, HumanJoints.UpperarmR })
        {
            figure.Joints[Figure.Index(joint)] *= turn;
        }

        Assert.Equal(degrees, MathF.Abs(GaitMeasures.ChestTurn([figure])), 0);
        Assert.Equal(keeps, MathF.Abs(GaitMeasures.ChestTurn([figure])) <= GaitMeasures.DirectionLimit);
    }

    [Fact]
    public void ALeanIsMeasuredTowardTheDirectionAsked()
    {
        Figure leaning = Move(Figure.Rest(), GaitMeasures.Left * Big, HumanJoints.Neck);

        Assert.Equal(Big, GaitMeasures.Lean(leaning, GaitMeasures.Left) - GaitMeasures.Lean(Figure.Rest(), GaitMeasures.Left), 4);
        Assert.Equal(-Big, GaitMeasures.Lean(leaning, -GaitMeasures.Left) - GaitMeasures.Lean(Figure.Rest(), -GaitMeasures.Left), 4);
        Assert.InRange(MathF.Abs(GaitMeasures.Lean(Figure.Rest(), GaitMeasures.Forward)), 0f, Figure.Pixel);
    }

    // Two seconds in which the pelvis has the height that `height` says, in units, and stands `side` beside its place.
    private static List<Figure> Dying(Func<float, float> height, Func<float, float>? side = null) =>
        [.. Enumerable.Range(0, 120).Select(i =>
        {
            float time = i * MotionStage.Frame;
            Figure figure = Figure.Rest();
            float drop = height(time) - figure.At(HumanJoints.Pelvis).Y;
            Lift(figure, drop, HumanJoints.Pelvis);
            return Move(figure, GaitMeasures.Left * (side?.Invoke(time) ?? 0f), HumanJoints.Pelvis);
        })];

    private const float Standing = 1.3f * Figure.Scale;

    // Falls like a stone to .1 in half a second.
    private static float Stone(float time) => MathF.Max(Standing - ((Standing - .1f) * time * time * 4f), .1f);

    private static List<string> Faults(List<Figure> frames) => GaitMeasures.Faults(GaitMeasures.Death(frames, MotionStage.Frame));

    [Fact]
    public void AFallWithWeightHasNoFault() => Assert.Empty(Faults(Dying(Stone)));

    [Fact]
    public void AFallAtOneSpeedIsSeen() =>
        Assert.Contains("ever faster", Assert.Single(Faults(Dying(t => MathF.Max(Standing - (t * (Standing - .1f) * 2f), .1f)))));

    [Fact]
    public void AFallThatStopsInTheAirIsSeen() =>
        Assert.Contains("over the ground", Assert.Single(Faults(Dying(t => MathF.Max(Stone(t), .45f)))));

    [Fact]
    public void ABodyThatRisesOrSlidesAfterTheFallIsSeen()
    {
        Assert.Contains("after it has come to rest", Assert.Single(Faults(Dying(t => t < 1.4f ? Stone(t) : .1f + ((t - 1.4f) * .05f)))));
        Assert.Contains("after it has come to rest", Assert.Single(Faults(Dying(Stone, t => MathF.Max(t - 1f, 0f) * .1f))));
    }

    [Fact]
    public void NoFallAtAllIsSeen() => Assert.NotEmpty(Faults(Dying(_ => Standing)));
}
