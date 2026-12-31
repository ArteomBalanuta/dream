using Dream.Simulation.Content;
using Dream.Simulation.SkillContracts;
using Xunit;
using static Dream.Simulation.SkillContracts.SkillMarkKind;

namespace Dream.Tests.Simulation.Content;

// Every number, mark, icon key and text of the shipped skills, written out. Nothing here is read back from
// skills.json or computed from the code under test.
public sealed class SkillContentTableTests
{
    private const int All = SkillDefinition.AllTargets;

    // The positional members, then the measures of a row.
    private static SkillDefinition Row(
        string key, string name, string description, SkillKind kind, int mana, int cooldown, float range = 0f,
        float arc = 0f, int maxTargets = All, int damage = 0, int heal = 0, float radius = 0f, float width = 0f,
        float height = 0f, int bolts = 0, float spread = 0f, int flight = 0, float clear = 0f, int percent = 0, int ticks = 0)
        => new(key, name, description, key, kind, mana, cooldown, range, arc, maxTargets, damage, heal)
        {
            Radius = radius,
            Width = width,
            Height = height,
            Bolts = bolts,
            SpreadDegrees = spread,
            FlightTicks = flight,
            ClearAbove = clear,
            StrengthenPercent = percent,
            StrengthenTicks = ticks
        };

    private static readonly SkillDefinition[] Table =
    [
        Row("skill.cleave", "Cleave", "A wide swing that hits everything in front of you.",
            SkillKind.MeleeArc, 5, 96, range: 3.5f, arc: 120f, damage: 80),
        Row("skill.bolt", "Bolt", "A bolt along your aim that stops at walls.",
            SkillKind.RangedBolt, 10, 64, range: 18f, maxTargets: 1, damage: 120),
        Row("skill.mend", "Mend", "Knit your own wounds.",
            SkillKind.SelfHeal, 15, 320, maxTargets: 1, heal: 35),
        Row("skill.whirlwind", "Whirlwind", "Spin twice and cut everything around you. You can walk while you spin.",
            SkillKind.MeleeSpin, 15, 384, damage: 70, radius: 3f),
        Row("skill.leap-slam", "Leap Slam", "Leap to a place and strike the ground where you land.",
            SkillKind.LeapStrike, 15, 512, range: 7f, damage: 130, radius: 2.5f),
        Row("skill.ground-slam", "Ground Slam", "Strike the ground and send a wave straight ahead.",
            SkillKind.GroundWave, 15, 384, range: 8f, damage: 120, width: 2.4f, height: 2f),
        Row("skill.dash-strike", "Dash Strike", "Rush forward and cut everyone on your way.",
            SkillKind.DashStrike, 10, 320, range: 5f, damage: 110, width: 2f, height: 1.5f),
        Row("skill.multishot", "Multishot", "Loose five bolts in a fan.",
            SkillKind.BoltFan, 15, 256, range: 14f, damage: 80, width: 1.8f, height: 1.5f, bolts: 5, spread: 40f, flight: 8),
        Row("skill.falling-star", "Falling Star", "Call down a star on a place under open sky.",
            SkillKind.FallingStar, 25, 768, range: 16f, damage: 200, radius: 3f, clear: 6f),
        Row("skill.frost-nova", "Frost Nova", "A ring of frost bursts from you and hits everything near.",
            SkillKind.RingBurst, 20, 512, damage: 100, radius: 5f),
        Row("skill.war-cry", "War Cry", "For ten seconds you deal a quarter more damage.",
            SkillKind.Shout, 20, 1280, percent: 25, ticks: 640)
    ];

    private sealed record Line(SkillMark[] Marks, int Lock, SkillMotionSpec? Motion);

    private static SkillMark M(SkillMarkKind kind, int tick) => new(kind, tick);

    private static SkillMotionSpec Stand(int hold) => new(SkillMotionKind.Stand, hold, 0, 0, 0, 0f);

    private static readonly Dictionary<string, Line> Timelines = new()
    {
        ["skill.cleave"] = new([M(StrikeBegin, 8), M(StrikeEnd, 14), M(End, 30)], 0, null),
        ["skill.bolt"] = new([], 0, null),
        ["skill.mend"] = new([], 0, null),
        ["skill.whirlwind"] = new([M(Strike, 10), M(Strike, 30), M(SpinEnd, 52), M(End, 72)], 52,
            new(SkillMotionKind.Free, 52, 0, 0, 0, 0f)),
        ["skill.leap-slam"] = new([M(Depart, 10), M(HoldBegin, 16), M(HoldEnd, 40), M(Arrive, 50), M(End, 75)], 50,
            new(SkillMotionKind.Leap, 50, 10, 40, 50, 7f)),
        ["skill.ground-slam"] = new([M(Strike, 20), M(WaveEnd, 44), M(End, 48)], 20, Stand(20)),
        ["skill.dash-strike"] = new([M(Depart, 5), M(HoldBegin, 9), M(HoldEnd, 11), M(Arrive, 21), M(End, 42)], 21,
            new(SkillMotionKind.Dash, 21, 5, 11, 21, 5f)),
        ["skill.multishot"] = new([M(Release, 14), M(End, 40)], 14, Stand(14)),
        ["skill.falling-star"] = new([M(Release, 32), M(Impact, 56), M(End, 60)], 32, Stand(32)),
        ["skill.frost-nova"] = new([M(Strike, 14), M(RingFull, 22), M(End, 44)], 14, Stand(14)),
        ["skill.war-cry"] = new([M(Strike, 14), M(End, 56)], 14, Stand(14))
    };

    [Fact]
    public void The_Shipped_Skills_Are_The_Table()
    {
        IReadOnlyList<SkillDefinition> shipped = ContentCatalog.Shipped.Skills;

        Assert.Equal(Table.Select(row => row.Key), shipped.Select(skill => skill.Key));
        for (int i = 0; i < Table.Length; i++)
        {
            // Timing compares by reference; Timing_And_Motion_Of_All_Eleven holds it.
            Assert.Equal(Table[i] with { Timing = shipped[i].Timing }, shipped[i]);
        }
    }

    [Fact]
    public void Timing_And_Motion_Of_All_Eleven()
    {
        Assert.Equal(11, Timelines.Count);
        foreach ((string key, Line line) in Timelines)
        {
            Assert.True(ContentCatalog.Shipped.TryGetSkill(key, out SkillDefinition? skill), key);
            SkillTiming timing = skill!.Timing;

            Assert.Equal(line.Marks, timing.Marks.ToArray());
            Assert.Equal(line.Marks.Select(mark => mark.Tick / 64f), timing.MarkSeconds.ToArray());
            Assert.Equal(line.Marks.Length == 0 ? 0 : line.Marks[^1].Tick, timing.EndTick);
            Assert.Equal(line.Lock, timing.LockTicks);
            Assert.Equal(line.Motion, timing.Motion);
            Assert.Equal(line.Motion?.Kind is SkillMotionKind.Leap or SkillMotionKind.Dash, timing.MovesBody);
        }
    }

    [Fact]
    public void Old_Kinds_Keep_Their_Wire_Values()
    {
        Assert.Equal(
            [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10],
            new[]
            {
                SkillKind.MeleeArc, SkillKind.RangedBolt, SkillKind.SelfHeal, SkillKind.MeleeSpin, SkillKind.LeapStrike,
                SkillKind.GroundWave, SkillKind.DashStrike, SkillKind.BoltFan, SkillKind.FallingStar, SkillKind.RingBurst,
                SkillKind.Shout
            }.Select(kind => (int)kind));
    }
}
