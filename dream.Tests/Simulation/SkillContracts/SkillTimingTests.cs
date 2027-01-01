using System.Runtime.InteropServices;
using Dream.Simulation.Content;
using Dream.Simulation.SkillContracts;
using Dream.Tests.Utilities;
using Xunit;

namespace Dream.Tests.Simulation.SkillContracts;

public sealed class SkillTimingTests
{
    private static SkillMark[] LeapMarks =>
    [
        new(SkillMarkKind.Depart, 10), new(SkillMarkKind.HoldBegin, 16), new(SkillMarkKind.HoldEnd, 40),
        new(SkillMarkKind.Arrive, 50), new(SkillMarkKind.End, 75),
    ];

    private static SkillMark[] DashMarks =>
    [
        new(SkillMarkKind.Depart, 5), new(SkillMarkKind.HoldBegin, 9), new(SkillMarkKind.HoldEnd, 11),
        new(SkillMarkKind.Arrive, 21), new(SkillMarkKind.End, 42),
    ];

    private static SkillMark[] SpinMarks =>
    [
        new(SkillMarkKind.Strike, 10), new(SkillMarkKind.Strike, 30), new(SkillMarkKind.SpinEnd, 52),
        new(SkillMarkKind.End, 72),
    ];

    private static SkillTiming Leap() => SkillTiming.Create(SkillKind.LeapStrike, LeapMarks, 50, 7f);

    [Fact]
    public void The_Kinds_Of_Marks_Have_Their_Values()
    {
        string[] names =
        [
            "Strike", "StrikeBegin", "StrikeEnd", "Release", "Impact", "Depart", "HoldBegin", "HoldEnd", "Arrive",
            "WaveEnd", "RingFull", "SpinEnd", "End",
        ];

        Assert.Equal(names, Enum.GetNames<SkillMarkKind>());
        Assert.Equal(Enumerable.Range(0, 13).Select(i => (byte)i), Enum.GetValues<SkillMarkKind>().Select(k => (byte)k));
        Assert.Equal(8, SkillTiming.MaxMarks);
        Assert.Equal(640, SkillTiming.MaxTicks);
    }

    [Fact]
    public void The_Skill_Kinds_Are_Appended()
    {
        string[] names =
        [
            "MeleeArc", "RangedBolt", "SelfHeal", "MeleeSpin", "LeapStrike", "GroundWave", "DashStrike", "BoltFan",
            "FallingStar", "RingBurst", "Shout",
        ];

        Assert.Equal(names, Enum.GetNames<SkillKind>());
        Assert.Equal(Enumerable.Range(0, 11), Enum.GetValues<SkillKind>().Select(k => (int)k));
    }

    [Fact]
    public void A_Definition_Without_New_Fields_Behaves_As_Before()
    {
        SkillDefinition skill = new("skill.x", "X", "x", "skill.x", SkillKind.SelfHeal, 1, 1, 0f, 0f, 1, 0, 5);

        Assert.Same(SkillTiming.None, skill.Timing);
        Assert.Equal(
            (0f, 0f, 0f, 0, 0f, 0, 0f, 0, 0),
            (skill.Radius, skill.Width, skill.Height, skill.Bolts, skill.SpreadDegrees, skill.FlightTicks,
                skill.ClearAbove, skill.StrengthenPercent, skill.StrengthenTicks));
    }

    // Kind, ticks of the marks, lock, range, and the motion expected (null for none).
    public static TheoryData<SkillKind, SkillMark[], int, float, SkillMotionSpec?> Timelines => new()
    {
        {
            SkillKind.MeleeArc,
            [new(SkillMarkKind.StrikeBegin, 8), new(SkillMarkKind.StrikeEnd, 14), new(SkillMarkKind.End, 30)],
            0, 3.5f, null
        },
        { SkillKind.MeleeSpin, SpinMarks, 52, 0f, new(SkillMotionKind.Free, 52, 0, 0, 0, 0f) },
        { SkillKind.LeapStrike, LeapMarks, 50, 7f, new(SkillMotionKind.Leap, 50, 10, 40, 50, 7f) },
        {
            SkillKind.GroundWave,
            [new(SkillMarkKind.Strike, 20), new(SkillMarkKind.WaveEnd, 44), new(SkillMarkKind.End, 48)],
            20, 8f, new(SkillMotionKind.Stand, 20, 0, 0, 0, 0f)
        },
        { SkillKind.DashStrike, DashMarks, 21, 5f, new(SkillMotionKind.Dash, 21, 5, 11, 21, 5f) },
        {
            SkillKind.BoltFan,
            [new(SkillMarkKind.Release, 14), new(SkillMarkKind.End, 40)],
            14, 14f, new(SkillMotionKind.Stand, 14, 0, 0, 0, 0f)
        },
        {
            SkillKind.FallingStar,
            [new(SkillMarkKind.Release, 32), new(SkillMarkKind.Impact, 56), new(SkillMarkKind.End, 60)],
            32, 16f, new(SkillMotionKind.Stand, 32, 0, 0, 0, 0f)
        },
        {
            SkillKind.RingBurst,
            [new(SkillMarkKind.Strike, 14), new(SkillMarkKind.RingFull, 22), new(SkillMarkKind.End, 44)],
            14, 0f, new(SkillMotionKind.Stand, 14, 0, 0, 0, 0f)
        },
        {
            SkillKind.Shout,
            [new(SkillMarkKind.Strike, 14), new(SkillMarkKind.End, 56)],
            14, 0f, new(SkillMotionKind.Stand, 14, 0, 0, 0, 0f)
        },
    };

    [Theory]
    [MemberData(nameof(Timelines))]
    public void Create_Makes_The_Timeline(SkillKind kind, SkillMark[] marks, int lockTicks, float range, SkillMotionSpec? motion)
    {
        SkillTiming timing = SkillTiming.Create(kind, marks, lockTicks, range);

        Assert.True(timing.HasMarks);
        Assert.Equal(marks, timing.Marks.ToArray());
        Assert.Equal(marks.Select(m => m.Tick / 64f), timing.MarkSeconds.ToArray());
        Assert.Equal(marks[^1].Tick, timing.EndTick);
        Assert.Equal(lockTicks, timing.LockTicks);
        Assert.Equal(motion, timing.Motion);
        Assert.Equal(kind is SkillKind.LeapStrike or SkillKind.DashStrike, timing.MovesBody);
        if (motion is not null)
        {
            Assert.True(timing.Motion!.Value.IsValid);
        }
    }

    [Fact]
    public void Create_Copies_The_Marks()
    {
        SkillMark[] marks = LeapMarks;
        SkillTiming timing = SkillTiming.Create(SkillKind.LeapStrike, marks, 50, 7f);

        marks[0] = new SkillMark(SkillMarkKind.Strike, 1);

        Assert.Equal(new SkillMark(SkillMarkKind.Depart, 10), timing.Marks.Span[0]);
    }

    [Fact]
    public void Create_Accepts_A_Motion_That_Is_Not_Valid()
    {
        // 8 m in 10 ticks is faster than a body may travel; the content rules say so with a path.
        SkillTiming timing = SkillTiming.Create(SkillKind.LeapStrike, LeapMarks, 0, 8f);

        Assert.False(timing.Motion!.Value.IsValid);
    }

    [Fact]
    public void Create_Refuses_What_It_Cannot_Take()
    {
        SkillMark strike = new(SkillMarkKind.Strike, 14);
        SkillMark end = new(SkillMarkKind.End, 56);

        void Refused(SkillMark[] marks, int lockTicks = 0, float range = 0f, SkillKind kind = SkillKind.Shout) =>
            Assert.ThrowsAny<ArgumentException>(() => SkillTiming.Create(kind, marks, lockTicks, range));

        Refused([]);
        Refused([end]);
        Refused([.. Enumerable.Range(1, 8).Select(i => new SkillMark(SkillMarkKind.Strike, i)), end]);
        Refused([new((SkillMarkKind)13, 14), end]);
        Refused([strike, end], kind: (SkillKind)11);
        Refused([strike, end], kind: (SkillKind)(-1));
        Refused([new(SkillMarkKind.Strike, -1), end]);
        Refused([strike, new(SkillMarkKind.End, 641)]);
        Refused([strike, new(SkillMarkKind.End, 14)]);
        Refused([strike, new(SkillMarkKind.End, 13)]);
        Refused([strike, new(SkillMarkKind.SpinEnd, 56)]);
        Refused([new(SkillMarkKind.End, 14), end]);
        Refused([strike, end], lockTicks: -1);
        Refused([strike, end], lockTicks: 57);
        Refused([strike, end], range: -1f);
        Refused([strike, end], range: float.NaN);
        Refused([strike, end], range: float.PositiveInfinity);

        foreach (SkillMarkKind needed in new[] { SkillMarkKind.Depart, SkillMarkKind.HoldEnd, SkillMarkKind.Arrive })
        {
            Refused([.. LeapMarks.Where(m => m.Kind != needed)], range: 7f, kind: SkillKind.LeapStrike);
            Refused([.. DashMarks.Where(m => m.Kind != needed)], range: 5f, kind: SkillKind.DashStrike);
        }

        // The bounds themselves are taken.
        SkillMark[] eight =
        [
            .. Enumerable.Range(0, 7).Select(i => new SkillMark(SkillMarkKind.Strike, i)),
            new(SkillMarkKind.End, 640),
        ];
        SkillTiming widest = SkillTiming.Create(SkillKind.Shout, eight, 640, 0f);
        Assert.Equal(8, widest.Marks.Length);
        Assert.Equal(640, widest.EndTick);
    }

    [Fact]
    public void Bounds_Of_Lock_And_End()
    {
        SkillTiming leap = Leap();

        Assert.False(leap.Locks(-1));
        Assert.True(leap.Locks(0));
        Assert.True(leap.Locks(49));
        Assert.True(leap.Locks(50));
        Assert.False(leap.Locks(51));

        Assert.False(leap.IsOver(-1));
        Assert.False(leap.IsOver(74));
        Assert.False(leap.IsOver(75));
        Assert.True(leap.IsOver(76));

        SkillTiming spin = SkillTiming.Create(SkillKind.MeleeSpin, SpinMarks, 52, 0f);
        Assert.Equal(10, spin.TickOf(SkillMarkKind.Strike));
        Assert.Equal(52, spin.TickOf(SkillMarkKind.SpinEnd));
        Assert.Equal(72, spin.TickOf(SkillMarkKind.End));
        Assert.Equal(-1, spin.TickOf(SkillMarkKind.Arrive));

        SkillTiming free = SkillTiming.Create(
            SkillKind.Shout, [new(SkillMarkKind.Strike, 14), new(SkillMarkKind.End, 56)], 0, 0f);
        Assert.False(free.Locks(0));
        Assert.False(free.Locks(-1));

        SkillTiming none = SkillTiming.None;
        Assert.False(none.HasMarks);
        Assert.Equal(0, none.Marks.Length);
        Assert.Equal(0, none.MarkSeconds.Length);
        Assert.Equal(0, none.EndTick);
        Assert.Equal(0, none.LockTicks);
        Assert.Null(none.Motion);
        Assert.False(none.MovesBody);
        Assert.Equal(-1, none.TickOf(SkillMarkKind.Strike));
        Assert.Equal(-1, none.TickOf(SkillMarkKind.End));
        Assert.False(none.Locks(0));
        Assert.False(none.IsOver(-1));
        Assert.False(none.IsOver(0));
        Assert.True(none.IsOver(1));
    }

    [Fact]
    public void Mark_Seconds_Is_One_Array()
    {
        SkillTiming leap = Leap();

        Assert.True(MemoryMarshal.TryGetArray(leap.MarkSeconds, out ArraySegment<float> first));
        Assert.True(MemoryMarshal.TryGetArray(leap.MarkSeconds, out ArraySegment<float> second));

        Assert.Same(first.Array, second.Array);
        Assert.Equal((0, 5), (first.Offset, first.Count));
    }

    [Fact]
    public void Unknown_Keys_Have_No_Timing()
    {
        Assert.Same(SkillTiming.None, SkillTiming.Of("skill.nope"));
        Assert.Same(SkillTiming.None, SkillTiming.Of(""));
        Assert.Same(SkillTiming.None, SkillTiming.Of(null));
        Assert.Same(SkillTiming.None, SkillTiming.Of("skill.bolt"));
        Assert.Same(SkillTiming.None, SkillTiming.Of("skill.mend"));

        // A known key has the timing of the shipped content, whatever its case.
        Assert.True(ContentCatalog.Shipped.TryGetSkill("skill.cleave", out SkillDefinition cleave));
        Assert.Same(cleave.Timing, SkillTiming.Of("SKILL.Cleave"));
    }

    [Fact]
    public void Extreme_Numbers_Never_Throw()
    {
        foreach (SkillTiming timing in new[] { SkillTiming.None, Leap() })
        {
            foreach (int age in new[] { int.MinValue, -1, 0, 1, int.MaxValue })
            {
                _ = timing.Locks(age);
                _ = timing.IsOver(age);
            }

            Assert.False(timing.Locks(int.MinValue));
            Assert.False(timing.Locks(int.MaxValue));
            Assert.False(timing.IsOver(int.MinValue));
            Assert.True(timing.IsOver(int.MaxValue));
            Assert.Equal(-1, timing.TickOf((SkillMarkKind)byte.MaxValue));
        }

        Assert.Same(SkillTiming.None, SkillTiming.Of(new string('x', 100_000)));

        // Only Create throws, and only an argument exception.
        foreach (int number in new[] { int.MinValue, int.MaxValue })
        {
            Assert.ThrowsAny<ArgumentException>(() => SkillTiming.Create(SkillKind.LeapStrike, LeapMarks, number, 7f));
            Assert.ThrowsAny<ArgumentException>(() => SkillTiming.Create(
                SkillKind.Shout, [new(SkillMarkKind.Strike, number), new(SkillMarkKind.End, number)], 0, 0f));
        }

        Assert.False(SkillTiming.Create(SkillKind.LeapStrike, LeapMarks, 50, 1e30f).Motion!.Value.IsValid);
    }

    [Fact]
    public void Members_Allocate_Nothing()
    {
        SkillTiming leap = Leap();
        int seen = 0;

        AllocationAssert.AtMost(0, () =>
        {
            seen += leap.Marks.Length + leap.MarkSeconds.Length + leap.EndTick + leap.LockTicks;
            seen += leap.TickOf(SkillMarkKind.Arrive) + leap.TickOf(SkillMarkKind.Strike);
            seen += leap.HasMarks && leap.MovesBody && leap.Motion is not null ? 1 : 0;
            seen += leap.Locks(3) && !leap.IsOver(3) ? 1 : 0;
            seen += SkillTiming.Of("skill.cleave").EndTick + SkillTiming.Of("skill.nope").EndTick + SkillTiming.Of(null).EndTick;
        });

        Assert.True(seen > 0);
    }
}
