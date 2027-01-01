using Xunit;

namespace Dream.Tests.Acceptance.Motion.GaitForm;

// The trunk leans into a curve and into a change of speed. Walking is too slow to ask for either.
public sealed class LeanTests
{
    [AcceptanceTheory("R157")]
    [InlineData(GaitCourse.Run)]
    [InlineData(GaitCourse.Sprint)]
    public Task R157_TheFigureLeansIntoTurns(float speed) =>
        GaitCourse.Within(() => GaitCourse.NoFaults(GaitCourse.TurnFaults(MotionStage.Open(), new Walker(), speed)));

    [AcceptanceTheory("R158")]
    [InlineData(GaitCourse.Run)]
    [InlineData(GaitCourse.Sprint)]
    public Task R158_TheFigureLeansIntoAcceleration(float speed) => GaitCourse.Within(() =>
        GaitCourse.NoFaults(GaitCourse.SurgeFaults(GaitCourse.StartAndStop(MotionStage.Open(), new Walker(), speed), speed)));
}
