using Dream.Simulation.Content;
using Dream.Simulation.Runtime;

namespace Dream.Simulation.SkillContracts;

public enum SkillMarkKind : byte
{
    Strike, StrikeBegin, StrikeEnd, Release, Impact, Depart, HoldBegin, HoldEnd, Arrive, WaveEnd, RingFull, SpinEnd, End
}

public readonly record struct SkillMark(SkillMarkKind Kind, int Tick);

// The timeline of a skill, in ticks from the start of the cast. Immutable.
public sealed class SkillTiming
{
    public const int MaxMarks = 8;
    public const int MaxTicks = 640;

    // Loading content reads None, so nothing static here may read the content.
    public static readonly SkillTiming None = new([], [], 0, null);      // no marks: Bolt, Mend, unknown keys

    private readonly SkillMark[] _marks;
    private readonly float[] _markSeconds;

    private SkillTiming(SkillMark[] marks, float[] markSeconds, int lockTicks, SkillMotionSpec? motion)
    {
        _marks = marks;
        _markSeconds = markSeconds;
        LockTicks = lockTicks;
        Motion = motion;
    }

    // Throws ArgumentException. Only content loading and tests call it; it allocates.
    // Takes a Motion that is not IsValid, and does not ask which marks a kind wants: the content rules do both.
    public static SkillTiming Create(SkillKind kind, ReadOnlySpan<SkillMark> marks, int lockTicks, float range)
    {
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentException($"Unknown skill kind {(int)kind}.", nameof(kind));
        }

        if (marks.Length < 2 || marks.Length > MaxMarks)
        {
            throw new ArgumentException($"A timeline has 2 to {MaxMarks} marks, not {marks.Length}.", nameof(marks));
        }

        int previous = -1;
        for (int i = 0; i < marks.Length; i++)
        {
            (SkillMarkKind mark, int tick) = marks[i];
            if (!Enum.IsDefined(mark) || tick <= previous || tick > MaxTicks)
            {
                throw new ArgumentException(
                    $"Mark {i} needs a known kind and a tick from 0 to {MaxTicks} above the one before.", nameof(marks));
            }

            if (mark == SkillMarkKind.End != (i == marks.Length - 1))
            {
                throw new ArgumentException("The End mark stands last, once.", nameof(marks));
            }

            previous = tick;
        }

        if (lockTicks < 0 || lockTicks > previous)
        {
            throw new ArgumentException($"The lock ends between tick 0 and the end, not at {lockTicks}.", nameof(lockTicks));
        }

        if (!float.IsFinite(range) || range < 0f)
        {
            throw new ArgumentException("The range is finite and not negative.", nameof(range));
        }

        SkillMark[] copy = marks.ToArray();
        float[] seconds = new float[copy.Length];
        for (int i = 0; i < copy.Length; i++)
        {
            seconds[i] = copy[i].Tick / (float)SimulationClock.AuthoritativeTicksPerSecond;
        }

        return new SkillTiming(copy, seconds, lockTicks, MotionOf(kind, copy, lockTicks, range));
    }

    // The shipped content; None for an unknown key.
    public static SkillTiming Of(string? skillKey) =>
        skillKey is not null && ContentCatalog.Shipped.TryGetSkill(skillKey, out SkillDefinition skill)
            ? skill.Timing
            : None;

    public ReadOnlyMemory<SkillMark> Marks => _marks;

    // Same count and order as Marks, ascending, the end last. One array for the life of the catalog, never
    // written again: readers may keep it.
    public ReadOnlyMemory<float> MarkSeconds => _markSeconds;

    public bool HasMarks => _marks.Length > 0;

    public int EndTick => _marks.Length > 0 ? _marks[^1].Tick : 0;      // 0 without marks

    public int LockTicks { get; }

    public SkillMotionSpec? Motion { get; }               // null for the old three

    // Motion is a Leap or a Dash.
    public bool MovesBody => Motion is { Kind: SkillMotionKind.Leap or SkillMotionKind.Dash };

    // The first of that kind, -1 if none.
    public int TickOf(SkillMarkKind kind)
    {
        foreach (SkillMark mark in _marks)
        {
            if (mark.Kind == kind)
            {
                return mark.Tick;
            }
        }

        return -1;
    }

    // Attacks and other skills are refused, jumping is barred.
    public bool Locks(int age) => LockTicks > 0 && age >= 0 && age <= LockTicks;

    public bool IsOver(int age) => age > EndTick;         // age > the last mark

    private static SkillMotionSpec? MotionOf(SkillKind kind, SkillMark[] marks, int lockTicks, float range) => kind switch
    {
        SkillKind.MeleeArc or SkillKind.RangedBolt or SkillKind.SelfHeal => null,
        SkillKind.LeapStrike => Travel(SkillMotionKind.Leap, marks, lockTicks, range),
        SkillKind.DashStrike => Travel(SkillMotionKind.Dash, marks, lockTicks, range),
        SkillKind.MeleeSpin => new SkillMotionSpec(SkillMotionKind.Free, lockTicks, 0, 0, 0, 0f),
        _ => new SkillMotionSpec(SkillMotionKind.Stand, lockTicks, 0, 0, 0, 0f)
    };

    private static SkillMotionSpec Travel(SkillMotionKind kind, SkillMark[] marks, int lockTicks, float range) =>
        new(
            kind,
            lockTicks,
            Required(marks, SkillMarkKind.Depart),
            Required(marks, SkillMarkKind.HoldEnd),
            Required(marks, SkillMarkKind.Arrive),
            range);

    private static int Required(SkillMark[] marks, SkillMarkKind kind)
    {
        foreach (SkillMark mark in marks)
        {
            if (mark.Kind == kind)
            {
                return mark.Tick;
            }
        }

        throw new ArgumentException($"A skill that travels needs a {kind} mark.", nameof(marks));
    }
}
