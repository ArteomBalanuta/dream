using Dream.Rendering.Contracts;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.Motion.Gaits;

// The measures on made-up frames: a good example passes and a bad one is seen.
public sealed class MotionStageTests
{
    // A rest pose carried forward at `speed`; the left foot, moved as a whole, stands from frame 5 to 24 and is lifted outside.
    private static List<Figure> Slides(float share, float height = 0f)
    {
        const float speed = 1f;
        List<Figure> frames = [];
        for (int i = 0; i < 30; i++)
        {
            float body = speed * i * MotionStage.Frame;
            bool stands = i is >= 5 and < 25;
            Figure rest = Figure.Rest();
            Matrix4 model = rest.Model * Matrix4.CreateTranslation(0f, 0f, body);
            float back = stands ? -(1f - share) * speed * (i - 5) * MotionStage.Frame / Figure.Scale : 0f;
            Matrix4 shift = Matrix4.CreateTranslation(0f, stands ? height : .3f, back);
            foreach (string joint in new[] { HumanJoints.FootL, HumanJoints.ToeL }) rest.Joints[Figure.Index(joint)] *= shift;
            frames.Add(rest with { Model = model });
        }

        return frames;
    }

    [Fact]
    public void AFootThatStaysHasNoSlide() => Assert.Equal(0f, Assert.Single(Feet.Stances(Slides(0f), left: true)).Share, 3);

    [Fact]
    public void AFootThatSlidesIsMeasured() => Assert.Equal(.1f, Assert.Single(Feet.Stances(Slides(.1f), left: true)).Share, 2);

    // A sprint at 4 units/s in frames of 1/120 s: the foot curves down to the ground and up again, still moving over it
    // there, stands for 14 frames in between and slides by `share` of the ground meanwhile.
    private static List<Figure> Sprint(float share)
    {
        const float step = 1f / 120f, speed = 4f;
        List<Figure> frames = [];
        float foot = 0f;
        for (int i = 0; i < 60; i++)
        {
            int away = Math.Max(Math.Max(23 - i, i - 36), 0);
            float gone = away * step;
            foot += away > 0 ? MathF.Min(100f * gone, 2.5f * speed) * step : share * speed * step;
            float body = speed * i * step;
            Figure rest = Figure.Rest();
            Matrix4 shift = Matrix4.CreateTranslation(0f, 13.5f * gone * gone, (foot - body) / Figure.Scale);
            foreach (string joint in new[] { HumanJoints.FootL, HumanJoints.ToeL }) rest.Joints[Figure.Index(joint)] *= shift;
            frames.Add(rest with { Model = rest.Model * Matrix4.CreateTranslation(0f, 0f, body) });
        }

        return frames;
    }

    [Fact]
    public void ComingDownAndLeavingAreNoSlide() => Assert.InRange(Assert.Single(Feet.Stances(Sprint(0f), left: true)).Share, 0f, .05f);

    [Fact]
    public void ASlideInASprintIsStillSeen() => Assert.InRange(Assert.Single(Feet.Stances(Sprint(.1f), left: true)).Share, .08f, .15f);

    [Fact]
    public void AFootThatGoesWithTheBodyDoesNotStand() => Assert.Empty(Feet.Stances(Slides(1f), left: true));

    [Fact]
    public void AFootInTheAirDoesNotStand() => Assert.Empty(Feet.Stances(Slides(0f, height: .04f), left: true));

    [Fact]
    public void TheRestPoseStandsOnTheGround()
    {
        Assert.Equal(0f, Feet.Lowest(Figure.Rest(), left: true), 5);
        Assert.Equal(0f, Feet.Lowest(Figure.Rest(), left: false), 5);
    }

    [Fact]
    public void ATurnIsMeasuredAgainstTheParent()
    {
        Figure before = Figure.Rest(), after = Figure.Rest();
        Matrix4 parentTurn = Matrix4.CreateRotationX(.4f);
        int thigh = Figure.Index(HumanJoints.ThighL), shin = Figure.Index(HumanJoints.ShinL);
        after.Joints[thigh] = parentTurn * after.Joints[thigh];
        after.Joints[shin] = Matrix4.CreateRotationY(MathHelper.DegreesToRadians(20f)) * parentTurn;

        Assert.Equal(20f, Figure.Degrees(before, after, shin), 2);
        Assert.Equal(MathHelper.RadiansToDegrees(.4f), Figure.Degrees(before, after, thigh), 2);
    }

    [Fact]
    public void PositiveDegreesGoToTheFiguresLeft()
    {
        Walker walker = new();
        walker.Move(2f, 90f);
        Assert.Equal(2f, walker.Facts.Velocity.X, 4);
        Assert.Equal(0f, walker.Facts.Velocity.Z, 4);
    }
}
