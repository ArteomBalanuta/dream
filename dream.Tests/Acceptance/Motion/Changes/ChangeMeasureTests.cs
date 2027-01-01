using Dream.Rendering.Contracts;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.Motion.Changes;

// The measures on made-up figures: a good example passes and a bad one of each rule is seen.
public sealed class ChangeMeasureTests
{
    // The rest pose with a joint, and all that hangs on it, turned about the joint.
    private static Figure Bent(Figure figure, string joint, float degrees, Vector3? axis = null)
    {
        int bent = Figure.Index(joint);
        Vector3 pivot = figure.Joints[bent].Row3.Xyz;
        Matrix4 turn = Matrix4.CreateTranslation(-pivot)
            * Matrix4.CreateFromAxisAngle(axis ?? Vector3.UnitX, MathHelper.DegreesToRadians(degrees))
            * Matrix4.CreateTranslation(pivot);
        Matrix4[] joints = [.. figure.Joints];
        for (int i = 0; i < joints.Length; i++)
        {
            int up = i;
            while (up >= 0 && up != bent) up = HumanJoints.Parents[up];
            if (up == bent) joints[i] *= turn;
        }

        return figure with { Joints = joints };
    }

    private static Figure Arm(float degrees) => Bent(Figure.Rest(), HumanJoints.UpperarmL, degrees);

    [Theory]
    [InlineData(20f, 10f, 5f, 10f)] // 10 added: within the limit
    [InlineData(30f, 10f, 5f, 20f)] // 20 added: a jump
    [InlineData(14f, 9f, 9f, 5f)] // REQ-6's example
    public void AChangeAddsWhatNeitherStateTurnsAlone(float change, float first, float second, float added)
    {
        Figure rest = Figure.Rest();
        (int joint, float degrees) = ChangeMeasures.Added(
            ChangeMeasures.Turns(rest, Arm(change)),
            ChangeMeasures.Turns(rest, Arm(first)),
            ChangeMeasures.Turns(rest, Arm(second)));

        Assert.Equal(added, degrees, 1);
        Assert.Equal(Figure.Index(HumanJoints.UpperarmL), joint);
        Assert.Equal(added > ChangeMeasures.MostAddedTurn, degrees > ChangeMeasures.MostAddedTurn);
    }

    [Fact]
    public void ABlendHasMostOfTheWayToGoAndACutNone()
    {
        Assert.InRange(ChangeMeasures.LeftToGo(Arm(0f), Arm(60f), Arm(5f))!.Value, ChangeMeasures.LeastLeftToGo, 1f);
        Assert.InRange(ChangeMeasures.LeftToGo(Arm(0f), Arm(60f), Arm(60f))!.Value, 0f, ChangeMeasures.LeastLeftToGo);
        Assert.Null(ChangeMeasures.LeftToGo(Arm(0f), Arm(10f), Arm(10f)));
    }

    [Fact]
    public void AStrideIsNotAtRest()
    {
        Figure rest = Figure.Rest();
        (float sole, float turn) = ChangeMeasures.FromRest(Bent(rest, HumanJoints.ThighL, -25f), [rest]);
        Assert.True(sole > Figure.Visible && turn > ChangeMeasures.VisibleTurn);

        (sole, turn) = ChangeMeasures.FromRest(Bent(rest, HumanJoints.Spine2, 1f), [rest, Bent(rest, HumanJoints.Spine2, 2f)]);
        Assert.True(sole <= Figure.Visible && turn <= ChangeMeasures.VisibleTurn);
    }

    [Fact]
    public void ABlendShowsNothingBeyondItsEnds()
    {
        (Figure, Figure)[] blends = [(Arm(0f), Arm(80f))];
        Assert.True(ChangeMeasures.Beyond(Arm(33f), blends, ChangeMeasures.Upper) < ChangeMeasures.VisibleTurn);
    }

    [Fact]
    public void AGestureOrADipIsBeyondABlend()
    {
        Figure rest = Figure.Rest();
        (Figure, Figure)[] blends = [(rest, Arm(80f))];
        Figure nod = Bent(Arm(40f), HumanJoints.Neck, 20f);
        Figure sunk = Arm(40f);
        for (int i = 0; i < sunk.Joints.Length; i++)
        {
            sunk.Joints[i] *= Matrix4.CreateTranslation(0f, -.2f, 0f);
        }

        Assert.True(ChangeMeasures.Beyond(nod, blends, ChangeMeasures.Upper) > ChangeMeasures.VisibleTurn);
        Assert.True(ChangeMeasures.Beyond(sunk, blends, ChangeMeasures.Upper) > ChangeMeasures.VisibleTurn);
    }

    [Fact]
    public void AStepLiftsAFoot()
    {
        Figure rest = Figure.Rest();
        Assert.True(ChangeMeasures.HighestStep([rest, Bent(rest, HumanJoints.ThighR, -30f)]) >= Figure.Visible);
        Assert.True(ChangeMeasures.HighestStep([rest, rest]) < Figure.Visible);
    }

    [Fact]
    public void AFigureLeftBehindOrNotTurnedIsSeen()
    {
        Figure rest = Figure.Rest();
        Vector3 centre = new(0f, Walker.BodyCentre, 0f);
        Assert.Null(ChangeMeasures.Lags(rest, centre, Vector3.UnitZ));
        Assert.NotNull(ChangeMeasures.Lags(rest, centre + new Vector3(.1f, 0f, 0f), Vector3.UnitZ));
        Assert.NotNull(ChangeMeasures.Lags(rest, centre, Vector3.UnitX));
        Assert.Equal(1f, Vector3.Dot(ChangeMeasures.HeadForward(rest), Vector3.UnitZ), 3);
    }
}
