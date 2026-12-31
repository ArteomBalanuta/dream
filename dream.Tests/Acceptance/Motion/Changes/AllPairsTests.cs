using Dream.Rendering.Contracts;
using Xunit;

namespace Dream.Tests.Acceptance.Motion.Changes;

/// <summary>
/// R135 and R136: every state into every state, at 8 phases of the first. Each change is drawn three times from the
/// same history: the old state going on, the change, and the change with <c>Discontinuity</c> set on its first frame.
/// The last one does not blend from before, so it draws the new state alone, at the phase the change gives it.
/// Leaving death is a respawn, which is not blended, so death is only ever the second state.
/// </summary>
public sealed class AllPairsTests
{
    private const int Phases = 8;
    private const int Window = 30;              // half a second: longer than every blend of the clip contract
    private const int SettleLoop = 90;
    private const int SettleBeforeOnce = 60;

    public static TheoryData<string> FirstStates => [.. MoveStates.All.Where(s => s.Name != "death").Select(s => s.Name)];

    // What a loop does when it runs alone: the turns of its joints at each phase that was reported.
    private sealed record Loop(int Frames, List<(float Phase, float[] Turns)> Cycle)
    {
        // The most each joint turns in the frames of the cycle that are within one frame of the phase.
        public float[] At(float phase)
        {
            static float Apart(float a, float b) => MathF.Abs(MathF.IEEERemainder(a - b, 1f));
            float near = MathF.Max(1f / Frames, Cycle.Min(c => Apart(c.Phase, phase)) + (.5f / Frames));
            float[][] found = [.. Cycle.Where(c => Apart(c.Phase, phase) <= near).Select(c => c.Turns)];
            return [.. Enumerable.Range(0, found[0].Length).Select(j => found.Max(t => t[j]))];
        }
    }

    private static Loop Measure(MotionStage stage, MoveState state)
    {
        Course course = new(stage);
        course.Enter(state);
        course.Tick(SettleLoop);
        Figure[] frames = course.Steps(240);

        // A cycle runs from one wrap of the reported phase to the next; without two, two seconds stand for it.
        int[] wraps = [.. Enumerable.Range(1, frames.Length - 1)
            .Where(i => frames[i - 1].Report.Phase - frames[i].Report.Phase > .5f)];
        (int first, int count) = wraps.Length >= 2 ? (wraps[0], wraps[1] - wraps[0]) : (1, 120);
        return new Loop(count,
            [.. Enumerable.Range(first, count).Select(i => (frames[i].Report.Phase, ChangeMeasures.Turns(frames[i - 1], frames[i])))]);
    }

    // The actor just before the switch, and the last frame drawn of it.
    private static (Course Course, Figure Last) Before(MotionStage stage, MoveState first, int frames)
    {
        Course course = new(stage);
        if (first.Loops)
        {
            course.Enter(first);
            course.Tick(SettleLoop + frames - 1);
        }
        else
        {
            course.Tick(SettleBeforeOnce);
            course.Enter(first);
            course.Tick(frames - 1);
        }

        return (course, course.Step());
    }

    private static Figure[] GoesOn(MotionStage stage, MoveState first, int frames)
    {
        (Course course, Figure last) = Before(stage, first, frames);
        return [last, .. course.Steps(Window)];
    }

    private static Figure[] Change(MotionStage stage, MoveState first, int frames, MoveState second, bool cut)
    {
        (Course course, Figure last) = Before(stage, first, frames);
        course.Enter(second);
        if (cut) course.Walker.Facts = course.Walker.Facts with { Discontinuity = true };
        return [last, .. course.Steps(Window)];
    }

    private static float[][] TurnsOf(Figure[] frames) =>
        [.. Enumerable.Range(1, frames.Length - 1).Select(i => ChangeMeasures.Turns(frames[i - 1], frames[i]))];

    private static float[] Most(float[][] turns, int from, int to) =>
        [.. Enumerable.Range(0, turns[0].Length).Select(j => Enumerable.Range(from, to - from + 1).Max(i => turns[i][j]))];

    // Frames of the second state alone, when it takes place once: its own frames after the cut. Should the cut draw
    // nothing but rest, the state is entered from a resting idle instead.
    private static Func<int, float[]> Once(MotionStage stage, MoveState second, Figure[] cut, Figure rest)
    {
        if (cut.Skip(1).Any(f => ChangeMeasures.Farthest(rest, f).Degrees > ChangeMeasures.VisibleTurn))
        {
            float[][] own = TurnsOf(cut);
            // The cut itself (turn 0) is not a turn of the clip. One frame either way, the two need not be in step.
            return i => Most(own, Math.Clamp(i - 1, 1, Window - 1), Math.Clamp(i + 1, 1, Window - 1));
        }

        (Course course, Figure last) = Before(stage, MoveStates.Idle, 1);
        course.Enter(second);
        float[][] entered = TurnsOf([last, .. course.Steps(Window)]);
        return i => Most(entered, Math.Max(i - 1, 0), Math.Min(i + 1, Window - 1));
    }

    [AcceptanceTheory("R135", "R136")]
    [MemberData(nameof(FirstStates))]
    public void R135_R136_EveryChangeFromThisStateIsBlended(string from)
    {
        MotionStage stage = MotionStage.Open();
        MoveState first = MoveStates.Named(from);
        Dictionary<string, Loop> loops = MoveStates.All.Where(s => s.Loops).ToDictionary(s => s.Name, s => Measure(stage, s));
        Figure rest = Before(stage, MoveStates.Idle, 1).Last;

        float worst = float.NegativeInfinity;
        string worstCase = "none";
        List<string> cuts = [];
        int judged = 0;
        for (int phase = 0; phase < Phases; phase++)
        {
            int frames = first.Loops
                ? 1 + (phase * loops[from].Frames / Phases)
                : Math.Max(1, (int)MathF.Round((phase + .5f) / Phases * first.Seconds / MotionStage.Frame));
            Figure[] goesOn = GoesOn(stage, first, frames);
            float[][] oldTurns = TurnsOf(goesOn);

            foreach (MoveState second in MoveStates.All)
            {
                Figure[] drawn = Change(stage, first, frames, second, cut: false);
                Figure[] alone = Change(stage, first, frames, second, cut: true);
                Func<int, float[]>? once = second.Loops ? null : Once(stage, second, alone, rest);
                for (int i = 0; i < Window; i++)
                {
                    float[] newTurns = once?.Invoke(i) ?? loops[second.Name].At(drawn[i + 1].Report.Phase);
                    (int joint, float added) = ChangeMeasures.Added(
                        ChangeMeasures.Turns(drawn[i], drawn[i + 1]), oldTurns[i], newTurns);
                    if (added <= worst) continue;
                    worst = added;
                    worstCase = $"{from} to {second}, phase {phase}/{Phases}, frame {i + 1}, {HumanJoints.Names[joint]}";
                }

                if (ChangeMeasures.LeftToGo(goesOn[1], alone[1], drawn[1]) is not { } left) continue;
                judged++;
                if (left < ChangeMeasures.LeastLeftToGo) cuts.Add($"{from} to {second}, phase {phase}/{Phases}: {left:0.##} left");
            }
        }

        Assert.True(judged > 0, $"from {from} no new state differs from the old one by more than "
            + $"{ChangeMeasures.MostAddedTurn} degrees in its first frame, so no change can be told from a cut");
        Assert.True(worst <= ChangeMeasures.MostAddedTurn && cuts.Count == 0,
            $"R136: a change adds {worst:0.#} degrees in one frame, limit {ChangeMeasures.MostAddedTurn}: {worstCase}\n"
            + $"R135: {cuts.Count} of {judged} judged changes show the new pose in their first frame, limit 0 "
            + $"(less than {ChangeMeasures.LeastLeftToGo} of the way left): {string.Join("; ", cuts.Take(8))}");
    }
}
