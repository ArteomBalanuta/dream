using Dream.Simulation.Content;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills.Support.Files;

// The eight new skills (R001) as the content has them.
internal static class Eight
{
    public const string WarCry = "skill.war-cry";

    private static readonly string[] Keys =
    [
        "skill.whirlwind", "skill.leap-slam", "skill.ground-slam", "skill.dash-strike",
        "skill.multishot", "skill.falling-star", "skill.frost-nova", WarCry
    ];

    public static IReadOnlyList<SkillDefinition> Rows(string id) => [.. Keys.Select(key => Row(id, key))];

    public static SkillDefinition Row(string id, string key)
    {
        Assert.True(ContentCatalog.Shipped.TryGetSkill(key, out SkillDefinition row), $"{id}: the content has no skill {key}");
        return row;
    }

    // One assertion for all the skills, so that the message names every one that fails.
    public static void NoneFails(string id, IReadOnlyCollection<string> failures) =>
        Assert.True(failures.Count == 0, $"{id}: {string.Join("; ", failures)}");
}
