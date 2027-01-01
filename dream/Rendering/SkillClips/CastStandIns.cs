using Dream.Rendering.SkillContracts;
using Dream.Simulation.Runtime;
using Dream.Simulation.SkillContracts;

namespace Dream.Rendering.SkillClips;

// Starts the old figure's swings for the running casts, late enough that the clip's strike falls on the hit.
// Allocates nothing.
public sealed class CastStandIns
{
    // A swing further behind than this, as of a cast learnt of late, is left out.
    private const float MaxOverdueSeconds = 0.1f;

    // The casts of the frame before and their ages then, and the same being filled for this frame.
    private int[] _serials = new int[RunningCast.MaxCasts];
    private float[] _ages = new float[RunningCast.MaxCasts];
    private int[] _nextSerials = new int[RunningCast.MaxCasts];
    private float[] _nextAges = new float[RunningCast.MaxCasts];
    private int _count;

    // Once per frame, after the casts were brought up to date.
    public void Advance(IRunningCasts casts, IOldFigureSwings swings)
    {
        int count = Math.Min(casts.Count, RunningCast.MaxCasts);
        for (int i = 0; i < count; i++)
        {
            ref readonly RunningCast cast = ref casts[i];
            _nextSerials[i] = cast.Serial;
            _nextAges[i] = cast.AgeSeconds;
            float before = AgeBefore(cast.Serial, i);
            foreach (ref readonly StandInSwing row in CastStandInPlan.Of(cast.SkillKey))
            {
                OldFigureSwing swing = CastStandInPlan.With(row.Swing, swings.HoldsBow(cast.CasterActorId));
                if (TryStart(in cast, in row, swing, out float start)
                    && before < start
                    && start <= cast.AgeSeconds
                    && cast.AgeSeconds - start <= MaxOverdueSeconds
                    && start <= cast.EndedAtSeconds)
                {
                    swings.Start(cast.CasterActorId, swing);
                }
            }
        }

        (_serials, _nextSerials) = (_nextSerials, _serials);
        (_ages, _nextAges) = (_nextAges, _ages);
        _count = count;
    }

    // Below every start for a cast seen for the first time.
    private float AgeBefore(int serial, int likelyIndex)
    {
        int index = likelyIndex < _count && _serials[likelyIndex] == serial
            ? likelyIndex
            : Array.IndexOf(_serials, serial, 0, _count);
        return index < 0 ? float.NegativeInfinity : _ages[index];
    }

    // The age at which the swing starts, from the marks of the running cast itself.
    private static bool TryStart(in RunningCast cast, in StandInSwing row, OldFigureSwing swing, out float start)
    {
        start = 0f;
        SkillTiming timing = SkillTiming.Of(cast.SkillKey);
        if (!TryMark(cast.Marks.Span, timing, row.First, row.Nth, out float first)
            || !TryMark(cast.Marks.Span, timing, row.Last, row.Nth, out float last))
        {
            return false;
        }

        float lead = CastStandInPlan.StrikeTicks(swing) / (float)SimulationClock.AuthoritativeTicksPerSecond;
        start = MathF.Max(0f, ((first + last) * 0.5f) - lead);
        return true;
    }

    private static bool TryMark(ReadOnlySpan<float> seconds, SkillTiming timing, SkillMarkKind kind, int nth, out float mark)
    {
        ReadOnlySpan<SkillMark> marks = timing.Marks.Span;
        for (int i = 0; i < marks.Length && i < seconds.Length; i++)
        {
            if (marks[i].Kind == kind && nth-- == 0)
            {
                mark = seconds[i];
                return true;
            }
        }

        mark = 0f;
        return false;
    }
}
