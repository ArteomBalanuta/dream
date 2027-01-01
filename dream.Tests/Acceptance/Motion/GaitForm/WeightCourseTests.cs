namespace Dream.Tests.Acceptance.Motion.GaitForm;

// One course that takes together what gives the figure weight: start, run, turn, stop and, last, a fall. A green
// result does not say that the figure looks heavy; the eye decides that.
public sealed class WeightCourseTests
{
    private const string ForTheEye =
        "For the eye: with DREAM_NEW_FIGURE=1 the user runs skills/capturing-dream-screenshots/scripts/capture.ps1 with the steps keysnap:w:40 (run), "
        + "keysnap:w+shift:40 (sprint) and keysnap:w+z:40 (walk), then plays start, turn, stop and a death, and judges whether "
        + "the figure moves with weight and whether the fall is heavy.";

    [AcceptanceFact("R036")]
    public Task R036_ThePlayerMovesWithWeight() => GaitCourse.Within(() =>
    {
        MotionStage stage = MotionStage.Open();
        Walker walker = new();

        GaitCourse.Surge surge = GaitCourse.StartAndStop(stage, walker, GaitCourse.Run);
        List<string> faults = GaitCourse.SurgeFaults(surge, GaitCourse.Run);
        faults.AddRange(GaitCourse.ShapeFaults(surge.Steady, GaitCourse.Run, "R144", "R145", "R146", "R147", "R148", "R149"));
        faults.AddRange(GaitCourse.TurnFaults(stage, walker, GaitCourse.Run));

        walker.Move(0f);
        walker.Run(stage, 1f);
        walker.Facts = walker.Facts with { IsAlive = false };
        faults.AddRange(GaitMeasures.Faults(GaitMeasures.Death(walker.Run(stage, 4f), MotionStage.Frame)).Select(f => "R165 in the course: " + f));

        if (faults.Count > 0) faults.Add(ForTheEye);
        GaitCourse.NoFaults(faults);
    });
}
