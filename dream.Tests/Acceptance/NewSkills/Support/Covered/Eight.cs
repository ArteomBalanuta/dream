using System.Text.Json.Nodes;
using Dream.Simulation.Content;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills.Support.Covered;

// The eight new skills as the content has them.
internal static class Eight
{
    public static SkillDefinition[] Skills(string id)
    {
        SkillDefinition[] eight =
        [
            .. ContentCatalog.Shipped.Skills.Where(skill =>
                skill.Kind is not (SkillKind.MeleeArc or SkillKind.RangedBolt or SkillKind.SelfHeal))
        ];
        Assert.True(eight.Length == 8, $"{id}: the content holds {eight.Length} new skills, not eight");
        return eight;
    }

    public static SkillDefinition Row(string id, string key)
    {
        Assert.True(ContentCatalog.Shipped.TryGetSkill(key, out SkillDefinition? skill), $"{id}: the content has no {key}");
        return skill!;
    }

    // Every mark and the lock of this row the same number of ticks later, which the content rules accept.
    public static void Later(JsonObject row, int ticks)
    {
        foreach (JsonNode? mark in row["marks"]!.AsArray())
        {
            mark!["at"] = (int)mark["at"]! + ticks;
        }

        if (row["lockTicks"] is { } held && (int)held > 0)
        {
            row["lockTicks"] = (int)held + ticks;
        }
    }
}
