using Dream.Rendering.Contracts;
using Dream.Simulation.Players;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.Motion.GaitForm;

/// <summary>
/// The figure moved as the game moves it, and what is wrong with what was drawn. The three gaits are the game's walk,
/// its default run and its sprint.
/// </summary>
internal static class GaitCourse
{
    public const float Walk = PlayerSimulationTuning.DefaultWalkSpeed;
    public const float Run = PlayerSimulationTuning.DefaultRunSpeed;
    public const float Sprint = PlayerSimulationTuning.DefaultSprintSpeed;

    // Contacts are judged on frames of 1/120 s.
    public const float Fine = 1f / 120f;

    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(60);

    /// <summary>Runs a test that steps the game, with a time limit of its own.</summary>
    public static Task Within(Action test) => Task.Run(test).WaitAsync(Limit);

    /// <summary>The frames of a steady movement, after two seconds to get into it.</summary>
    public static List<Figure> Steady(float speed, float degrees = 0f, float seconds = Fine)
    {
        MotionStage stage = MotionStage.Open();
        Walker walker = new();
        walker.Move(speed, degrees);
        walker.Run(stage, 2f, seconds);
        return walker.Run(stage, 4f, seconds);
    }

    /// <summary>One cycle: from one landing of the left foot to its next; empty when the foot does not stand twice.</summary>
    public static List<Figure> Cycle(IReadOnlyList<Figure> frames)
    {
        List<Feet.Stance> stances = Feet.Stances(frames, left: true);
        return stances.Count < 2 ? [] : [.. frames.Skip(stances[0].Lands).Take(stances[1].Lands - stances[0].Lands)];
    }

    /// <summary>What R144 to R149 ask of a gait, by id. A value that could not be measured is NaN and a fault.</summary>
    public static List<string> ShapeFaults(IReadOnlyList<Figure> frames, float speed, params string[] ids)
    {
        List<Figure> cycle = Cycle(frames);
        List<string> faults = [];
        void Ask(string id, string what, float value)
        {
            if (ids.Contains(id) && !(value >= Figure.Visible))
            {
                faults.Add($"{id} at {speed} units/s: {what} is {value:0.0000} units, at least {Figure.Visible:0.0000} is asked (2 px)"
                    + (float.IsNaN(value) ? $"; nothing to measure, the cycle has {cycle.Count} frames" : string.Empty));
            }
        }

        foreach (bool left in new[] { true, false })
        {
            string side = left ? "left" : "right";
            Ask("R144", $"the lift of the {side} knee against its hip in the swing", GaitMeasures.KneeLift(frames, left));
            Ask("R145", $"the {side} heel below the toe at contact", GaitMeasures.HeelFirst(frames, left));
            Ask("R146", $"the {side} toe below the heel at the end of the stance", GaitMeasures.ToeLast(frames, left));
        }

        Ask("R147", "the sideways way or the roll of the pelvis", MathF.Max(GaitMeasures.PelvisSide(cycle), GaitMeasures.PelvisRoll(cycle)));
        Ask("R148", "the turn of a shoulder against the pelvis and the legs", GaitMeasures.CounterTurn(cycle));
        Ask("R149", "the height the pelvis moves over a cycle", GaitMeasures.PelvisHeight(cycle));
        Ask("R149", "the sideways way of the pelvis over a cycle", GaitMeasures.PelvisSide(cycle));
        return faults;
    }

    /// <summary>
    /// R157: while the figure runs a curve of 180 degrees a second its trunk tilts inward, whichever way the curve goes,
    /// and on the straight it stands upright to the sides.
    /// </summary>
    public static List<string> TurnFaults(MotionStage stage, Walker walker, float speed)
    {
        const float rate = MathF.PI;
        List<string> faults = [];
        foreach (float side in new[] { 1f, -1f })
        {
            walker.Move(speed);
            walker.Run(stage, 1f);
            Vector3 aside = Vector3.Cross(Vector3.UnitY, walker.Facts.Facing.Normalized());
            float straight = walker.Run(stage, 1f).Average(f => GaitMeasures.Lean(f, aside));

            float inward = 0f;
            int counted = 0;
            for (int i = 0; i < 90; i++)
            {
                Vector3 facing = walker.Facts.Facing.Normalized();
                Vector3 left = Vector3.Cross(Vector3.UnitY, facing);
                (float sin, float cos) = MathF.SinCos(side * rate * MotionStage.Frame);
                walker.Facts = walker.Facts with { Facing = (facing * cos) + (left * sin) };
                walker.Move(speed);
                Figure drawn = walker.Step(stage);
                // The first third of a second is the way into the curve.
                if (i < 20) continue;
                inward += GaitMeasures.Lean(drawn, Vector3.Cross(Vector3.UnitY, walker.Facts.Facing) * side);
                counted++;
            }

            inward /= counted;
            string way = side > 0f ? "left" : "right";
            if (!(inward >= Figure.Visible))
            {
                faults.Add($"R157 at {speed} units/s, turning {way}: the neck leans {inward:0.0000} units inward, "
                    + $"at least {Figure.Visible:0.0000} is asked");
            }

            if (!(MathF.Abs(straight) <= Figure.Pixel))
            {
                faults.Add($"R157 at {speed} units/s, on the straight before turning {way}: the neck stands {straight:0.0000} "
                    + $"units aside, at most {Figure.Pixel:0.0000} is upright");
            }
        }

        return faults;
    }

    /// <summary>What the trunk did fore and aft while the figure started, ran and stopped.</summary>
    public readonly record struct Surge(float Start, float SteadyMean, float SteadyMost, float SteadyLeast, float Stop, List<Figure> Steady);

    /// <summary>
    /// From rest to <paramref name="speed"/> and back with the simulation's acceleration and deceleration. Start and stop
    /// are the farthest the neck goes forward and back within .4 s of the change.
    /// </summary>
    public static Surge StartAndStop(MotionStage stage, Walker walker, float speed)
    {
        Vector3 ahead = walker.Facts.Facing.Normalized();
        walker.Move(0f);
        walker.Run(stage, 1f, Fine);

        List<float> start = Ramp(stage, walker, speed, PlayerSimulationTuning.DefaultGroundAcceleration, ahead);
        walker.Run(stage, 1.5f, Fine);
        List<Figure> steady = walker.Run(stage, 2f, Fine);
        float[] lean = [.. steady.Select(f => GaitMeasures.Lean(f, ahead))];
        List<float> stop = Ramp(stage, walker, 0f, PlayerSimulationTuning.DefaultGroundDeceleration, ahead);

        return new Surge(start.Max(), lean.Average(), lean.Max(), lean.Min(), stop.Min(), steady);
    }

    private static List<float> Ramp(MotionStage stage, Walker walker, float to, float acceleration, Vector3 ahead)
    {
        List<float> lean = [];
        float speed = walker.Facts.Velocity.Length;
        for (int i = 0; i < 48; i++)
        {
            speed = speed < to ? MathF.Min(speed + (acceleration * Fine), to) : MathF.Max(speed - (acceleration * Fine), to);
            walker.Move(speed);
            lean.Add(GaitMeasures.Lean(walker.Step(stage, Fine), ahead));
        }

        return lean;
    }

    /// <summary>
    /// R158: the trunk tilts forward into the start and back into the stop, and is upright in between. A sprint may carry
    /// the trunk forward by itself, so only the run is asked to be upright fore and aft; at both speeds the start has to
    /// go visibly beyond what the steady gait does.
    /// </summary>
    public static List<string> SurgeFaults(Surge surge, float speed)
    {
        List<string> faults = [];
        void Ask(bool met, string what)
        {
            if (!met) faults.Add($"R158 at {speed} units/s: {what}");
        }

        Ask(surge.Start >= Figure.Visible,
            $"the neck goes {surge.Start:0.0000} units forward at the start, at least {Figure.Visible:0.0000} is asked");
        Ask(surge.Start - surge.SteadyMost >= Figure.Visible,
            $"the start takes the neck {surge.Start - surge.SteadyMost:0.0000} units beyond the steady gait, at least {Figure.Visible:0.0000} is asked");
        Ask(surge.Stop <= -Figure.Visible,
            $"the neck comes to {surge.Stop:0.0000} units at the stop, {-Figure.Visible:0.0000} or farther back is asked");
        Ask(surge.SteadyLeast - surge.Stop >= Figure.Visible,
            $"the stop takes the neck {surge.SteadyLeast - surge.Stop:0.0000} units behind the steady gait, at least {Figure.Visible:0.0000} is asked");
        Ask(speed > Run || MathF.Abs(surge.SteadyMean) < Figure.Visible,
            $"at steady speed the neck stands {surge.SteadyMean:0.0000} units forward, under {Figure.Visible:0.0000} is upright");
        return faults;
    }

    public static void NoFaults(List<string> faults) => Assert.True(faults.Count == 0, string.Join("\n", faults));
}
