using Dream.Rendering.Contracts;
using Xunit;

namespace Dream.Tests.Acceptance.Motion.Stances;

// A skill's clip that carries the figure away from where it is, and one whose moments the cast's marks set.
public sealed class RootAndMarksTests
{
    [AcceptanceTheory("R293")]
    [InlineData(0f)]
    [InlineData(1.72f)]
    public void R293_TheRootCarriesTheFigureAwayAndBack(float speed)
    {
        using StageFolder folder = AddedByDataTests.WithSkills(MadeSkills.Dash);

        // Both figures get the same positions from the simulation; only what is drawn may differ.
        AddedByDataTests.Played played = AddedByDataTests.Cast(folder, MadeSkills.Dash, speed);

        AddedByDataTests.AssertPlayed(MadeSkills.Dash, played);
        AddedByDataTests.AssertLeavesAndReturns(played, offset => offset.Z, MadeSkills.DashForward);
    }

    [AcceptanceTheory("R294")]
    [InlineData(.25f)]
    [InlineData(1f)]
    [InlineData(null)]
    public void R294_TheCastsMarksSetWhenTheClipReachesItsMoment(float? mark)
    {
        using StageFolder folder = AddedByDataTests.WithSkills(MadeSkills.Slam);

        AddedByDataTests.Played played = AddedByDataTests.Cast(folder, MadeSkills.Slam, marks: mark is { } set ? [set] : []);

        AddedByDataTests.AssertPlayed(MadeSkills.Slam, played);
        float reached = StanceMeasures.Peak(played.Control, played.Cast, HumanJoints.UpperarmL).Frame * MotionStage.Frame;
        float due = mark ?? MadeSkills.Mark;
        // A frame of 1/60 s to each side, and half of one for where the cast falls.
        Assert.True(MathF.Abs(reached - due) <= 2.5f * MotionStage.Frame,
            $"with {(mark is null ? "no marks" : $"the mark {mark:0.00} s")} the clip peaks at {reached:0.00} s, due {due:0.00} s");
    }
}
