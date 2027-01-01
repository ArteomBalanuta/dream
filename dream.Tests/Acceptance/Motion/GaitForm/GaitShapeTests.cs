using Xunit;

namespace Dream.Tests.Acceptance.Motion.GaitForm;

// The form of walk, run and sprint, each on its own: what the legs, the pelvis and the shoulders do.
public sealed class GaitShapeTests
{
    private static Task Shape(float speed, string id) =>
        GaitCourse.Within(() => GaitCourse.NoFaults(GaitCourse.ShapeFaults(GaitCourse.Steady(speed), speed, id)));

    [AcceptanceTheory("R144")]
    [InlineData(GaitCourse.Walk)]
    [InlineData(GaitCourse.Run)]
    [InlineData(GaitCourse.Sprint)]
    public Task R144_TheSwingingKneeComesUp(float speed) => Shape(speed, "R144");

    [AcceptanceTheory("R145")]
    [InlineData(GaitCourse.Walk)]
    [InlineData(GaitCourse.Run)]
    [InlineData(GaitCourse.Sprint)]
    public Task R145_TheHeelMeetsTheGroundFirst(float speed) => Shape(speed, "R145");

    [AcceptanceTheory("R146")]
    [InlineData(GaitCourse.Walk)]
    [InlineData(GaitCourse.Run)]
    [InlineData(GaitCourse.Sprint)]
    public Task R146_TheToeLeavesTheGroundLast(float speed) => Shape(speed, "R146");

    [AcceptanceTheory("R147")]
    [InlineData(GaitCourse.Walk)]
    [InlineData(GaitCourse.Run)]
    [InlineData(GaitCourse.Sprint)]
    public Task R147_TheHipsSway(float speed) => Shape(speed, "R147");

    [AcceptanceTheory("R148")]
    [InlineData(GaitCourse.Walk)]
    [InlineData(GaitCourse.Run)]
    [InlineData(GaitCourse.Sprint)]
    public Task R148_TheShouldersTurnAgainstTheHips(float speed) => Shape(speed, "R148");

    [AcceptanceTheory("R149")]
    [InlineData(GaitCourse.Walk)]
    [InlineData(GaitCourse.Run)]
    [InlineData(GaitCourse.Sprint)]
    public Task R149_TheCentreOfMassMoves(float speed) => Shape(speed, "R149");
}
