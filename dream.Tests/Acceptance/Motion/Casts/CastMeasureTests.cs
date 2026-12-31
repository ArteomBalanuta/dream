using Dream.Rendering.Contracts;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.Motion.Casts;

/// <summary>Each cast measure on made-up figures: a good example passes, a bad one for each of its rules fails.</summary>
public sealed class CastMeasureTests
{
    // Puts the grip socket of one hand at a world point, its item axis (+Y) along `along`.
    private static Figure Holding(Figure figure, bool left, Vector3 at, Vector3? along = null)
    {
        Vector3 y = (along ?? Vector3.UnitZ).Normalized();
        Vector3 x = Vector3.Cross(y, MathF.Abs(y.Y) < .9f ? Vector3.UnitY : Vector3.UnitX).Normalized();
        Vector3 z = Vector3.Cross(x, y);
        Matrix4[] sockets = [.. figure.Sockets];
        sockets[HumanJoints.SocketIndexOf(CastMeasures.Grip(left))] = new Matrix4(
            new Vector4(x, 0f), new Vector4(y, 0f), new Vector4(z, 0f), new Vector4(at / Figure.Scale, 1f));
        return figure with { Sockets = sockets };
    }

    private static Figure Reaching(float degrees, bool left = false)
    {
        Figure rest = Figure.Rest();
        return Holding(rest, left, CastMeasures.Shoulder(rest, left) + (CastMeasures.Aim(degrees) * .3f));
    }

    private static Figure Moved(Figure figure, string joint, Vector3 by)
    {
        Matrix4[] joints = [.. figure.Joints];
        joints[Figure.Index(joint)] *= Matrix4.CreateTranslation(by / Figure.Scale);
        return figure with { Joints = joints };
    }

    [Theory]
    [InlineData(0f, false, true)]
    [InlineData(0f, true, true)]
    [InlineData(14f, false, true)]
    [InlineData(16f, false, false)]
    [InlineData(-30f, true, false)]
    public void AHandReachingAlongTheAim_IsWithinTheLimit(float off, bool left, bool within)
    {
        float aimed = 20f;
        float error = CastMeasures.AimError(Reaching(aimed + off, left), Figure.Rest(), CastMeasures.Aim(aimed));
        Assert.Equal(within, error <= CastMeasures.AimDegrees);
    }

    [Fact]
    public void AHandThatDidNotMove_DoesNotCountAsAimed()
    {
        Figure held = Reaching(0f);
        Assert.Equal(float.PositiveInfinity, CastMeasures.AimError(held, held, CastMeasures.Aim(0f)));
    }

    [Theory]
    [InlineData(0f, true)]
    [InlineData(90f, false)]
    public void AStaffsHead_CountsWhenItPointsAlongTheAim(float pointing, bool within)
    {
        Figure rest = Figure.Rest();
        // The hands stay under their shoulders, so only the head of the staff can be along the aim.
        Vector3 at = CastMeasures.Shoulder(rest, false) - (Vector3.UnitY * .1f);
        Figure before = Holding(rest, false, at, Vector3.UnitY);
        Figure cast = Holding(rest, false, at, CastMeasures.Aim(pointing));
        float error = CastMeasures.AimError(cast, before, CastMeasures.Aim(0f), Vector3.UnitY * 10f);
        Assert.Equal(within, error <= CastMeasures.AimDegrees);
    }

    [Theory]
    [InlineData(11f, true)]
    [InlineData(9f, false)]
    public void HandsApart_TakesTheFartherHand(float pixels, bool other)
    {
        Figure rest = Figure.Rest();
        Figure moved = Holding(rest, false, CastMeasures.Hand(rest, false) + (Vector3.UnitY * (pixels * Figure.Pixel)));
        Assert.Equal(other, CastMeasures.HandsApart(rest, moved) >= CastMeasures.OtherPose);
    }

    [Theory]
    [InlineData(false, .5f, true)]
    [InlineData(false, 2f, false)]
    [InlineData(true, .5f, true)]
    [InlineData(true, 2f, false)]
    public void TheOtherHand_IsOnTheSecondGripWithinAPixel(bool mainInLeft, float pixels, bool on)
    {
        var second = new Vector3(0f, -.3f, 0f);
        Figure figure = Holding(Figure.Rest(), mainInLeft, new Vector3(0f, .6f, .2f), Vector3.UnitY) with { MainHandInLeft = mainInLeft };
        Vector3 grip = CastMeasures.ItemPoint(figure, mainInLeft, second);
        figure = Holding(figure, !mainInLeft, grip + (Vector3.UnitX * (pixels * Figure.Pixel)));
        Assert.Equal(on, CastMeasures.OffGrip(figure, second) <= Figure.Pixel);
    }

    [Theory]
    [InlineData(HumanJoints.Pelvis, 3f, true)]
    [InlineData(HumanJoints.FootL, 3f, true)]
    [InlineData(HumanJoints.ShinR, 1f, false)]
    [InlineData(HumanJoints.Head, 30f, false)]
    public void TheLowerBody_MovesWhenPelvisKneeOrFootDoes(string joint, float pixels, bool moves)
    {
        Figure rest = Figure.Rest();
        Figure moved = Moved(rest, joint, Vector3.UnitZ * (pixels * Figure.Pixel));
        Assert.Equal(moves, CastMeasures.LowerBodyApart(rest, moved) >= Figure.Visible);
    }

    private static Figure BladeAt(float degrees, float radius, float height)
    {
        Vector3 toTip = CastMeasures.Aim(-degrees);
        Vector3 tip = ((toTip * radius) + (Vector3.UnitY * height)) * CastMeasures.WorldPerMetre;
        Vector3 fist = tip - (toTip * (CastMeasures.BladeMetres * CastMeasures.WorldPerMetre));
        return Holding(Figure.Rest(), false, fist, toTip);
    }

    [Theory]
    // On the path: its left end, middle and right end.
    [InlineData(0f, -60f, 1f, 1.4f, true)]
    [InlineData(.5f, 0f, 1f, 1.2f, true)]
    [InlineData(1f, 60f, 1f, 1f, true)]
    // One bad example for each tolerance, and the mirrored sweep.
    [InlineData(.5f, 12f, 1f, 1.2f, false)]
    [InlineData(.5f, 0f, 1.2f, 1.2f, false)]
    [InlineData(.5f, 0f, 1f, 1.35f, false)]
    [InlineData(0f, 60f, 1f, 1.4f, false)]
    public void ABladeTip_IsOnTheTrailOnlyWithinEachTolerance(float progress, float degrees, float radius, float height, bool on)
    {
        string? off = CastMeasures.OffPath(BladeAt(degrees, radius, height), progress);
        Assert.True(on == (off is null), off ?? "the blade counts as on the trail");
    }
}
