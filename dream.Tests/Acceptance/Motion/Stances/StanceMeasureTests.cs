using Dream.Rendering.Contracts;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.Motion.Stances;

// The measures on made-up figures: a good example passes and a bad one is seen.
public sealed class StanceMeasureTests
{
    private const float Unit = Figure.Scale;

    // The rest figure with the grip socket put at a place (model units) and its item pointing along `shaft`.
    private static Figure Holding(Figure figure, bool left, Vector3 at, Vector3 shaft)
    {
        Vector3 y = shaft.Normalized();
        Vector3 x = Vector3.Cross(y, MathF.Abs(y.Z) < .9f ? Vector3.UnitZ : Vector3.UnitX).Normalized();
        Matrix4[] sockets = [.. figure.Sockets];
        sockets[HumanJoints.SocketIndexOf(left ? HumanJoints.GripL : HumanJoints.GripR)] =
            new Matrix4(new Vector4(x, 0f), new Vector4(y, 0f), new Vector4(Vector3.Cross(x, y), 0f), new Vector4(at, 1f));
        return figure with { Sockets = sockets };
    }

    private static Figure Turned(Figure figure, float degrees) =>
        figure with { Model = figure.Model * Matrix4.CreateRotationY(MathHelper.DegreesToRadians(degrees)) };

    private static Figure Bent(Figure figure, string joint, float degrees)
    {
        Matrix4[] joints = [.. figure.Joints];
        int index = Figure.Index(joint);
        Vector3 pivot = joints[index].Row3.Xyz;
        joints[index] = Matrix4.CreateRotationX(MathHelper.DegreesToRadians(degrees)) * Matrix4.CreateTranslation(pivot);
        return figure with { Joints = joints };
    }

    [Fact]
    public void AHandHeldHigherIsRaisedAndOneLeftHangingIsNot()
    {
        Figure hanging = Figure.Rest();
        Figure raised = Holding(hanging, false, new(-.43f, 1.3f, .2f), Vector3.UnitZ);

        Assert.InRange(StanceMeasures.Raised([raised], [hanging], left: false), Figure.Visible, 1f);
        Assert.Equal(0f, StanceMeasures.Raised([hanging], [hanging], left: false), 4);
    }

    [Fact]
    public void AHandOnTheShaftIsToldFromOneBesideIt()
    {
        Figure main = Holding(Figure.Rest(), false, new(-.2f, 1.4f, .4f), new(1f, 0f, 0f));
        Figure on = Holding(main, true, new(.2f, 1.4f, .4f), Vector3.UnitX);
        Figure off = Holding(main, true, new(.2f, 1.5f, .4f), Vector3.UnitX);

        Assert.InRange(StanceMeasures.OffShaft(on, mainLeft: false), 0f, Figure.Pixel);
        Assert.InRange(StanceMeasures.AlongShaft(on, mainLeft: false), Figure.Visible, 1f);
        Assert.True(StanceMeasures.OffShaft(off, mainLeft: false) > Figure.Pixel);
    }

    [Fact]
    public void AShaftAtTheSideIsToldFromOneAcrossTheChest()
    {
        Figure side = Holding(Figure.Rest(), false, new(-.43f, 1.2f, .1f), Vector3.UnitY);
        Figure across = Holding(Figure.Rest(), false, new(-.2f, 1.8f, .1f), Vector3.UnitX);

        Assert.True(StanceMeasures.Lateral(side, left: false) < -.18f);
        Assert.True(StanceMeasures.ShaftFromChest(side, mainLeft: false) >= .22f);
        Assert.True(StanceMeasures.ShaftFromChest(across, mainLeft: false) < .22f);
        Assert.True(StanceMeasures.Lateral(Holding(Figure.Rest(), false, new(0f, 1.2f, .3f), Vector3.UnitY), false) > -.18f);
    }

    [Fact]
    public void AShaftOnTheShoulderIsToldFromOneHeldLow()
    {
        // Grip in front of the chest, the shaft running back over the right shoulder.
        Figure resting = Holding(Figure.Rest(), false, new(-.275f, 1.7f, .45f), new(0f, .5f, -.5f));
        Figure low = Holding(Figure.Rest(), false, new(-.43f, 1.0f, .05f), Vector3.UnitZ);

        (float near, bool above) = StanceMeasures.ShaftFromShoulder(resting);
        Assert.True(near <= .25f && above, $"{near} {above}");
        Assert.True(StanceMeasures.ShaftFromShoulder(low).Distance > .25f);
    }

    [Fact]
    public void ADifferentStanceIsSeenAndTheSameIsNot()
    {
        Figure rest = Figure.Rest();

        Assert.Equal(0f, StanceMeasures.Apart(rest, rest), 4);
        Assert.True(StanceMeasures.Apart(rest, Holding(rest, false, new(-.43f, 1.005f, .05f), Vector3.UnitY)) >= Figure.Visible);
    }

    [Fact]
    public void TurnsAreCountedAndASwayIsNone()
    {
        Figure rest = Figure.Rest();

        Assert.Equal(3f, StanceMeasures.Turns([.. Enumerable.Range(0, 73).Select(i => Turned(rest, 15f * i))]), 2);
        Assert.True(StanceMeasures.Turns([.. Enumerable.Range(0, 73).Select(i => Turned(rest, 30f * MathF.Sin(i / 5f)))]) < .2f);
    }

    [Fact]
    public void ThePeakOfATurnAndTheWayOfTheRootAreFound()
    {
        Figure rest = Figure.Rest();
        Figure[] control = [rest, rest, rest, rest];
        Figure[] cast = [rest, Bent(rest, HumanJoints.UpperarmL, -40f), Bent(rest, HumanJoints.UpperarmL, -120f), rest];
        Figure moved = rest with { Model = rest.Model * Matrix4.CreateTranslation(0f, 0f, 1f * Unit) };

        (int frame, float degrees) = StanceMeasures.Peak(control, cast, HumanJoints.UpperarmL);
        Assert.Equal(2, frame);
        Assert.Equal(120f, degrees, 1);
        Assert.Equal(0f, StanceMeasures.Peak(control, control, HumanJoints.UpperarmL).Degrees, 2);
        Vector3[] offsets = StanceMeasures.RootOffsets([rest, rest], [moved, rest]);
        Assert.Equal(Unit, offsets[0].Z, 4);
        Assert.Equal(0f, offsets[1].Length, 4);
    }
}
