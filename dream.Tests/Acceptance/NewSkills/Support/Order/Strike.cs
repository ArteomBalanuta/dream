using Dream.Simulation.Content;
using Dream.Simulation.SkillContracts;

namespace Dream.Tests.Acceptance.NewSkills.Support.Order;

// What R119 and R129 ask of the watched pose, on plain numbers.
internal static class Strike
{
    // A figure moves for a cast when its pose changes several times as fast as when it stands, and by more than 2 cm in a
    // frame (both own reading; the idle loop of the base stays far below).
    public static bool Moves(float peak, float idle) => peak > Math.Max(3f * idle, 0.02f);

    // The fastest movement; a cut is none.
    public static Motion Fastest(IEnumerable<Motion> frames) => frames.Where(f => !f.Cut).MaxBy(f => f.Distance);

    // The ticks from the start on which a skill's clip may strike: every mark at which it hits, releases or lands, and for
    // what travels (a dash, a wave) the whole way, as it hits all along it.
    public static List<int> Ticks(SkillDefinition row)
    {
        SkillTiming timing = row.Timing;
        List<int> ticks = [];
        foreach (SkillMark mark in timing.Marks.Span)
        {
            if (mark.Kind is SkillMarkKind.Strike or SkillMarkKind.Release or SkillMarkKind.Impact or SkillMarkKind.Arrive)
            {
                ticks.Add(mark.Tick);
            }
        }

        if (row.Kind == SkillKind.DashStrike)
        {
            Span(timing.TickOf(SkillMarkKind.Depart), timing.TickOf(SkillMarkKind.Arrive));
        }
        else if (row.Kind == SkillKind.GroundWave)
        {
            Span(timing.TickOf(SkillMarkKind.Strike), timing.TickOf(SkillMarkKind.WaveEnd));
        }

        // A blow with a window, as Cleave's.
        if (timing.TickOf(SkillMarkKind.StrikeBegin) is var begin and >= 0)
        {
            Span(begin, timing.TickOf(SkillMarkKind.StrikeEnd));
        }

        return ticks;

        void Span(int from, int to) => ticks.AddRange(Enumerable.Range(from, Math.Max(0, to - from + 1)));
    }

    // Within 2 ticks, about 30 ms: the frame of the scene may lag the server by one.
    public static bool OnAStrike(long age, IEnumerable<int> ticks) => ticks.Any(tick => Math.Abs(age - tick) <= 2);
}
