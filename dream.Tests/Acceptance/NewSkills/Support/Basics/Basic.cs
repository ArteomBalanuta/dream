using Dream.Simulation.Content;
using Dream.Simulation.Players;
using Dream.Simulation.SkillContracts;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills.Support.Basics;

// The eleven skills by key and name, the place where they are tried, and how one is cast there.
internal static class Basic
{
    public static readonly (string Key, string Name)[] OldThree =
        [("skill.cleave", "Cleave"), ("skill.bolt", "Bolt"), ("skill.mend", "Mend")];

    public static readonly (string Key, string Name)[] Eight =
    [
        ("skill.whirlwind", "Whirlwind"), ("skill.leap-slam", "Leap Slam"), ("skill.ground-slam", "Ground Slam"),
        ("skill.dash-strike", "Dash Strike"), ("skill.multishot", "Multishot"), ("skill.falling-star", "Falling Star"),
        ("skill.frost-nova", "Frost Nova"), ("skill.war-cry", "War Cry")
    ];

    // The body's centre on the flat ground of the shipped map, whose top is at 1. The cast goes along +Z.
    public static readonly Vector3 Origin = new(44.5f, 1.5f, 38f);

    // How far ahead the place of a skill that is aimed at a place lies.
    public const float PlaceAhead = 4f;

    public static SkillDefinition Row(string id, string key)
    {
        Assert.True(ContentCatalog.Shipped.TryGetSkill(key, out SkillDefinition row), $"{id}: the content has no row {key}");
        return row;
    }

    // The point on the ground this far from below the caster.
    public static Vector3 Ground(float side, float ahead) => new(Origin.X + side, Origin.Y - 0.5f, Origin.Z + ahead);

    // Where an enemy stands that the skill must reach: well inside its range or radius, and beside the landing place of a
    // skill that is aimed at a place.
    public static Vector3 Near(SkillDefinition row) => CastChecks.NeedsTarget(row.Kind)
        ? Ground(row.Radius * 0.5f, PlaceAhead)
        : Ground(0f, Math.Min(PlaceAhead, (row.Range > 0f ? row.Range : row.Radius) * 0.6f));

    // Back to the origin, then the cast: along +Z, or at the place 4 m ahead.
    public static Answer Cast(Fighter caster, SkillDefinition row)
    {
        caster.Place(Origin);
        return caster.Cast(row.Key, Vector3.UnitZ, CastChecks.NeedsTarget(row.Kind) ? Ground(0f, PlaceAhead) : null);
    }

    // Steps until no mana comes back for a while, so that what is missing after a cast is what it took.
    public static void AwayFromRegen(Arena arena)
    {
        while (arena.Tick % PlayerManaRules.RegenIntervalTicks is < 1 or > 20)
        {
            arena.Step();
        }
    }

    // Until the cast is over, so that neither its lock nor a hit of it reaches into the next one.
    public static void Finish(Arena arena, SkillDefinition row, ulong start)
    {
        while (arena.Tick <= start + (ulong)Math.Max(row.Timing.EndTick, 8))
        {
            arena.Step();
        }
    }

    public static string Said(Answer answer) => answer.Raw == null ? "no answer" : $"\"{answer.Reason}\"";

    public static void None(string id, IReadOnlyList<string> problems) =>
        Assert.True(problems.Count == 0, $"{id}: {string.Join("; ", problems)}");
}
