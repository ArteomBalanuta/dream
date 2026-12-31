using Dream.Rendering.Contracts;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.Motion.Changes;

/// <summary>
/// Stopping, starting and turning on the spot. "Motion that neither idle nor gait has" is read as a frame that no blend
/// of a frame of the idle and a frame of a gait draws. A lean, or a free arm, passes this as well as an authored start
/// does: the test only refuses the plain cross-fade, and the user judges the motion itself in a capture.
/// </summary>
public sealed class StartStopTurnTests
{
    private const int Settle = 90;
    private const int Phases = 8;

    private static readonly (string Name, float Speed, float Degrees)[] Stops =
    [
        ("walk", MoveStates.WalkSpeed, 0f), ("run", MoveStates.RunSpeed, 0f), ("sprint", MoveStates.SprintSpeed, 0f),
        ("strafe-left", MoveStates.RunSpeed, 90f), ("strafe-right", MoveStates.RunSpeed, -90f),
        ("backpedal", MoveStates.RunSpeed, 180f),
    ];

    private static Figure[] Resting(MotionStage stage, int frames)
    {
        Course course = new(stage);
        course.Tick(Settle);
        return course.Steps(frames);
    }

    // Two seconds of a steady gait, after it has settled.
    private static Figure[] Going(MotionStage stage, float speed, float degrees = 0f)
    {
        Course course = new(stage);
        course.Enter(MoveStates.Gait("going", speed, degrees));
        course.Tick(Settle);
        return course.Steps(120);
    }

    // Every pair of an idle frame and a frame of one of the gaits, and every pair of two gaits at the same reported
    // phase, which a blend by speed draws.
    private static List<(Figure, Figure)> Blends(Figure[] rest, params Figure[][] gaits)
    {
        Figure[] still = [.. rest.Where((_, i) => i % 15 == 0)];
        List<(Figure, Figure)> blends = [];
        foreach (Figure[] gait in gaits)
        {
            blends.AddRange(from idle in still from step in gait.Where((_, i) => i % 2 == 0) select (idle, step));
            blends.AddRange(from other in gaits
                            where !ReferenceEquals(other, gait)
                            from step in gait.Where((_, i) => i % 4 == 0)
                            select (step, other.MinBy(f => MathF.Abs(MathF.IEEERemainder(f.Report.Phase - step.Report.Phase, 1f)))!));
        }

        return blends;
    }

    [AcceptanceFact("R137")]
    public void R137_AfterAStopTheFigureSettlesIntoItsIdleAndStays()
    {
        MotionStage stage = MotionStage.Open();
        Figure[] rest = Resting(stage, 240);
        List<string> wrong = [];
        foreach ((string name, float speed, float degrees) in Stops)
        {
            for (int phase = 0; phase < Phases; phase++)
            {
                Course course = new(stage);
                course.Enter(MoveStates.Gait(name, speed, degrees));
                course.Tick(Settle + (phase * 60 / Phases));
                course.Enter(MoveStates.Idle);
                // A second for the .2 s blend of the contract and a stop motion; then three more in which it stays.
                course.Tick(60);
                (float sole, float turn) = course.Steps(180)
                    .Select(f => ChangeMeasures.FromRest(f, rest))
                    .Aggregate((a, b) => (MathF.Max(a.Sole, b.Sole), MathF.Max(a.Turn, b.Turn)));
                if (sole > Figure.Visible || turn > ChangeMeasures.VisibleTurn)
                {
                    wrong.Add($"{name} at {speed}, phase {phase}/{Phases}: a sole {sole:0.###} world units and a joint "
                        + $"{turn:0.#} degrees from the idle");
                }
            }
        }

        Assert.True(wrong.Count == 0, $"between 1 and 4 s after a stop, limits {Figure.Visible:0.###} world units and "
            + $"{ChangeMeasures.VisibleTurn} degrees: {string.Join("; ", wrong.Take(8))} ({wrong.Count} cases)");
    }

    [AcceptanceFact("R154")]
    public void R154_StartingToMoveShowsAStartMotion()
    {
        MotionStage stage = MotionStage.Open();
        Figure[] rest = Resting(stage, 240);
        Figure[][] gaits = [Going(stage, MoveStates.WalkSpeed), Going(stage, MoveStates.RunSpeed), Going(stage, MoveStates.SprintSpeed)];
        List<(Figure, Figure)> blends = Blends(rest, gaits);
        List<string> wrong = [];
        foreach ((string name, float speed, _) in Stops.Take(3))
        {
            Course course = new(stage);
            course.Tick(Settle);
            course.Enter(MoveStates.Gait(name, speed, 0f));
            float most = course.Steps(36).Where((_, i) => i % 2 == 0)
                .Max(f => ChangeMeasures.Beyond(f, blends, ChangeMeasures.Upper));
            if (most <= ChangeMeasures.VisibleTurn) wrong.Add($"{name} at {speed}: {most:0.#} degrees beyond");
        }

        Assert.True(wrong.Count == 0, "in the .6 s after starting, no frame shows more than a blend of idle and gaits does "
            + $"(limit: beyond it by over {ChangeMeasures.VisibleTurn} degrees): {string.Join("; ", wrong)}");
    }

    [AcceptanceFact("R155")]
    public void R155_CeasingToMoveShowsAStopMotion()
    {
        MotionStage stage = MotionStage.Open();
        Figure[] rest = Resting(stage, 240);
        Figure[][] gaits = [Going(stage, MoveStates.WalkSpeed), Going(stage, MoveStates.RunSpeed), Going(stage, MoveStates.SprintSpeed)];
        List<(Figure, Figure)> blends = Blends(rest, gaits);
        List<string> wrong = [];
        foreach ((string name, float speed, _) in Stops.Take(3))
        {
            for (int phase = 0; phase < 4; phase++)
            {
                Course course = new(stage);
                course.Enter(MoveStates.Gait(name, speed, 0f));
                course.Tick(Settle + (phase * 15));
                course.Enter(MoveStates.Idle);
                float most = course.Steps(48).Where((_, i) => i % 2 == 0)
                    .Max(f => ChangeMeasures.Beyond(f, blends, ChangeMeasures.Upper));
                if (most <= ChangeMeasures.VisibleTurn) wrong.Add($"{name} at {speed}, phase {phase}/4: {most:0.#} degrees beyond");
            }
        }

        Assert.True(wrong.Count == 0, "in the .8 s after stopping, no frame shows more than a blend of idle and gaits does "
            + $"(limit: beyond it by over {ChangeMeasures.VisibleTurn} degrees): {string.Join("; ", wrong)}");
    }

    [AcceptanceFact("R156")]
    public void R156_ATurnOnTheSpotStepsIntoTheNewFacing()
    {
        MotionStage stage = MotionStage.Open();
        Figure[] rest = Resting(stage, 240);
        List<(Figure, Figure)> blends = Blends(rest,
            Going(stage, MoveStates.WalkSpeed), Going(stage, MoveStates.RunSpeed),
            Going(stage, MoveStates.WalkSpeed, 90f), Going(stage, MoveStates.WalkSpeed, -90f));
        Assert.True(ChangeMeasures.HighestStep(rest) < Figure.Visible, "the idle lifts a foot by itself, so no step can be told");
        List<string> wrong = [];
        foreach (Vector3 facing in new[] { Vector3.UnitX, -Vector3.UnitX })
        {
            Course course = new(stage);
            course.Tick(Settle);
            course.Walker.Facts = course.Walker.Facts with { Facing = facing };
            Figure[] turn = course.Steps(90);
            float step = ChangeMeasures.HighestStep(turn);
            float most = turn.Where((_, i) => i % 3 == 0).Max(f => ChangeMeasures.Beyond(f, blends, ChangeMeasures.Body));
            if (step < Figure.Visible || most <= ChangeMeasures.VisibleTurn)
            {
                wrong.Add($"to {facing}: the higher foot rises {step:0.###} world units (at least {Figure.Visible:0.###}), "
                    + $"{most:0.#} degrees beyond idle and gaits (over {ChangeMeasures.VisibleTurn})");
            }
        }

        Assert.True(wrong.Count == 0, $"a turn of the facing by 90 degrees on the spot: {string.Join("; ", wrong)}");
    }
}
