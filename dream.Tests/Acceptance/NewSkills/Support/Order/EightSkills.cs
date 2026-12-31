using Dream.Simulation.Content;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills.Support.Order;

// The eight new skills and how a test aims each. Kinds, ticks and sizes are read from the content, never written out.
internal static class EightSkills
{
    // War Cry stands last: what it leaves on the caster would be part of every cast after it.
    public static readonly string[] Keys =
    [
        "skill.whirlwind", "skill.leap-slam", "skill.ground-slam", "skill.dash-strike", "skill.multishot",
        "skill.falling-star", "skill.frost-nova", "skill.war-cry"
    ];

    // Where the casts are made: the shipped ground is flat for more than 8 m around this place (body centre).
    public static readonly Vector3 Caster = new(44.5f, 1.5f, 42f);

    public static SkillDefinition Row(string id, string key)
    {
        Assert.True(ContentCatalog.Shipped.TryGetSkill(key, out SkillDefinition row), $"{id}: the content has no {key}");
        return row;
    }

    // The place on the ground a skill is aimed at when it takes a place; null for one that takes a direction.
    public static Vector3? Target(SkillDefinition row) => row.Kind switch
    {
        SkillKind.LeapStrike => new Vector3(Caster.X, 1f, Caster.Z + 4f),
        SkillKind.FallingStar => new Vector3(Caster.X, 1f, Caster.Z + 5f),
        _ => null
    };
}
