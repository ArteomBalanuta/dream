using Dream.Rendering.Animation;
using Dream.Rendering.Contracts;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.ActorAnimation;

// A change of direction counts the stride from each gait's own landing: the foot that stands goes on standing.
public sealed class MotionStandingFootTests
{
    [Theory]
    [InlineData(90f, -90f)]
    [InlineData(-90f, 90f)]
    [InlineData(0f, -90f)]
    [InlineData(-90f, 0f)]
    [InlineData(180f, -90f)]
    [InlineData(-90f, 180f)]
    public void AFootThatStandsBeforeAChangeStandsAfterIt(float from, float to)
    {
        MadeUpMoves clips = new();
        for (int eighth = 0; eighth < 8; eighth++)
        {
            MotionCourse course = new(clips);
            course.Go(1.72f, from);
            course.Run(1.5f + (eighth * .6f / 8f));
            bool[] stood = Standing(course);
            if (!stood[0] && !stood[1])
            {
                continue;
            }

            // A foot at the end of its stance lifts without any change: a twin that goes on says which one does.
            MotionCourse twin = new(clips);
            twin.Go(1.72f, from);
            twin.Run(1.5f + (eighth * .6f / 8f));
            Standing(twin);
            bool[] goesOn = Standing(twin);

            course.Go(1.72f, to);
            bool[] stands = Standing(course);
            for (int foot = 0; foot < 2; foot++)
            {
                Assert.True(!stood[foot] || !goesOn[foot] || stands[foot], $"foot {foot} lifts at phase {eighth}/8");
            }
        }
    }

    // Whether each foot is on the ground and keeps its place through the next two frames.
    private static bool[] Standing(MotionCourse course)
    {
        Vector3[][] before = [MotionRig.Sole(course.Step(), true), MotionRig.Sole(course.Pose, false)];
        Vector3[][] now = [MotionRig.Sole(course.Step(), true), MotionRig.Sole(course.Pose, false)];
        return
        [
            .. Enumerable.Range(0, 2).Select(foot => Enumerable.Range(0, 4).Any(point =>
                now[foot][point].Y < MotionMeasures.OnGround && before[foot][point].Y < MotionMeasures.OnGround
                && (now[foot][point] - before[foot][point]).Xz.Length < .004f)),
        ];
    }
}
