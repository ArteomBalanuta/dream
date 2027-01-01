using Dream.Rendering.Contracts;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.Motion.GaitForm;

// The joints of a gait move along curves. Judged are the thighs and the upper arms. A knee and an ankle may turn sharply
// for good reason when the foot meets the ground, so they are left out. The frames are 1/240 s apart.
public sealed class GaitCurveTests
{
    private static readonly (string Joint, string End)[] Judged =
    [
        (HumanJoints.ThighL, HumanJoints.ShinL), (HumanJoints.ThighR, HumanJoints.ShinR),
        (HumanJoints.UpperarmL, HumanJoints.ForearmL), (HumanJoints.UpperarmR, HumanJoints.ForearmR),
    ];

    [AcceptanceTheory("R150")]
    [InlineData(GaitCourse.Walk)]
    [InlineData(GaitCourse.Run)]
    [InlineData(GaitCourse.Sprint)]
    public Task R150_TheJointsMoveAlongCurves(float speed) => GaitCourse.Within(() =>
    {
        List<Figure> frames = GaitCourse.Steady(speed, seconds: 1f / 240f);
        List<string> faults = [];
        foreach ((string joint, string end) in Judged)
        {
            // A joint that does not take the end of its limb 2 px far has no curve to judge.
            float length = (HumanJoints.RestPositions[Figure.Index(end)] - HumanJoints.RestPositions[Figure.Index(joint)]).Length;
            float least = MathHelper.RadiansToDegrees(Figure.Visible / (length * Figure.Scale));
            float swing = GaitMeasures.Swing(frames, joint);
            float corner = GaitMeasures.SharpestCorner(frames, joint);
            if (!(swing >= least)) faults.Add($"R150 at {speed} units/s: {joint} turns {swing:0.0} degrees, at least {least:0.0} is asked");
            else if (!(corner < GaitMeasures.CornerLimit))
            {
                faults.Add($"R150 at {speed} units/s: the speed of {joint} changes by {corner:0.00} of its range within two frames, "
                    + $"under {GaitMeasures.CornerLimit} is asked (a wave of up to 5 keys cannot stay under .50)");
            }
        }

        GaitCourse.NoFaults(faults);
    });
}
