using Dream.Simulation.Content;

namespace Dream.Simulation.SkillContracts;

public enum SkillMarkKind : byte
{
    Strike, StrikeBegin, StrikeEnd, Release, Impact, Depart, HoldBegin, HoldEnd, Arrive, WaveEnd, RingFull, SpinEnd, End
}

public readonly record struct SkillMark(SkillMarkKind Kind, int Tick);

public sealed class SkillTiming
{
    public const int MaxMarks = 8;
    public const int MaxTicks = 640;
    public static readonly SkillTiming None = new();      // no marks: Bolt, Mend, unknown keys

    private SkillTiming()
    {
    }

    // Throws ArgumentException. Only content loading and tests call it; it allocates.
    public static SkillTiming Create(SkillKind kind, ReadOnlySpan<SkillMark> marks, int lockTicks, float range) =>
        throw new NotImplementedException();

    public static SkillTiming Of(string? skillKey) => throw new NotImplementedException();

    public ReadOnlyMemory<SkillMark> Marks => throw new NotImplementedException();
    public ReadOnlyMemory<float> MarkSeconds => throw new NotImplementedException();
    public bool HasMarks => throw new NotImplementedException();
    public int EndTick => throw new NotImplementedException();
    public int LockTicks => throw new NotImplementedException();
    public SkillMotionSpec? Motion => throw new NotImplementedException();
    public bool MovesBody => throw new NotImplementedException();

    public int TickOf(SkillMarkKind kind) => throw new NotImplementedException();
    public bool Locks(int age) => throw new NotImplementedException();
    public bool IsOver(int age) => throw new NotImplementedException();
}
