using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.Motion.GaitForm;

// The figure faces one way and travels another: the legs go with the travel, the chest stays with the aim. This shows the
// line of the stride, not how hips and feet are turned to get it.
public sealed class LegTurnTests
{
    [AcceptanceTheory("R065")]
    [InlineData(GaitCourse.Walk, 0f)]
    [InlineData(GaitCourse.Walk, 45f)]
    [InlineData(GaitCourse.Walk, 90f)]
    [InlineData(GaitCourse.Walk, 135f)]
    [InlineData(GaitCourse.Walk, 180f)]
    [InlineData(GaitCourse.Walk, -135f)]
    [InlineData(GaitCourse.Walk, -90f)]
    [InlineData(GaitCourse.Walk, -45f)]
    [InlineData(GaitCourse.Run, 0f)]
    [InlineData(GaitCourse.Run, 45f)]
    [InlineData(GaitCourse.Run, 90f)]
    [InlineData(GaitCourse.Run, 135f)]
    [InlineData(GaitCourse.Run, 180f)]
    [InlineData(GaitCourse.Run, -135f)]
    [InlineData(GaitCourse.Run, -90f)]
    [InlineData(GaitCourse.Run, -45f)]
    public Task R065_TheLegsTurnTowardTheTravel(float speed, float degrees) => GaitCourse.Within(() =>
    {
        List<Figure> frames = GaitCourse.Steady(speed, degrees);
        // The walker faces +Z and positive degrees go to its left, +X.
        (float sin, float cos) = MathF.SinCos(MathHelper.DegreesToRadians(degrees));
        Vector3 travel = (GaitMeasures.Forward * cos) + (GaitMeasures.Left * sin);

        List<string> faults = [];
        foreach (bool left in new[] { true, false })
        {
            float off = GaitMeasures.StrideOffTravel(frames, left, travel);
            if (!(off <= GaitMeasures.DirectionLimit))
            {
                faults.Add($"R065 at {speed} units/s toward {degrees} degrees: the stride of the {(left ? "left" : "right")} leg is "
                    + $"{off:0.0} degrees off the travel, at most {GaitMeasures.DirectionLimit} is asked (NaN: no visible stride)");
            }
        }

        float chest = GaitMeasures.ChestTurn(frames);
        if (!(MathF.Abs(chest) <= GaitMeasures.DirectionLimit))
        {
            faults.Add($"R065 at {speed} units/s toward {degrees} degrees: the chest is turned {chest:0.0} degrees from the aim, "
                + $"at most {GaitMeasures.DirectionLimit} is asked");
        }

        GaitCourse.NoFaults(faults);
    });
}
