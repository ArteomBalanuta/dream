using System.Text.RegularExpressions;
using Dream.Simulation.Content;
using Dream.Tests.Integration;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills.Support.Covered;

// The text of the tests outside this folder, to ask whether a subject of the new skills has tests. The reading is
// lenient: a file counts for a skill when it names the skill, does what the subject needs and speaks of the subject.
internal static class TestSources
{
    // Not counted: these folders' own tests, the tests of the contract types and of the content table, which name
    // skills without casting them.
    private static readonly string[] Skipped = ["/Acceptance/", "/SkillContracts/", "/Simulation/Content/", "/bin/", "/obj/"];

    public static IReadOnlyList<string> Read(string id)
    {
        string root = Path.Combine(RepoRoot.Find(), "dream.Tests");
        string[] texts =
        [
            .. Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
                .Where(path => !Skipped.Any(folder => path.Replace('\\', '/').Contains(folder, StringComparison.Ordinal)))
                .Select(path => Counted(File.ReadAllText(path)))
        ];
        Assert.True(texts.Length > 100, $"{id}: only {texts.Length} test files found under {root}");
        return texts;
    }

    // The source without its comments and without the test methods that expect a skill to be refused as unknown:
    // naming a skill there is no test of it.
    public static string Counted(string source)
    {
        string code = Regex.Replace(source, @"^\s*//.*$", "", RegexOptions.Multiline);
        string[] parts = Regex.Split(code, @"(?=^\s*\[(?:Fact|Theory)\b)", RegexOptions.Multiline);
        return string.Concat(parts.Where(part =>
            !part.Contains("unknown skill", StringComparison.Ordinal) && !part.Contains("UnknownSkill", StringComparison.Ordinal)));
    }

    // The keys of the skills for which no file has all of it. every: patterns that must each occur in that file.
    public static string[] Missing(IReadOnlyList<string> sources, IEnumerable<SkillDefinition> skills, params string[] every)
    {
        string[] speaking = [.. sources.Where(source => every.All(pattern => Regex.IsMatch(source, pattern)))];
        return [.. skills.Where(skill => !speaking.Any(source => Names(source, skill))).Select(skill => skill.Key)];
    }

    // By key, by kind, or by walking over every row of the content.
    private static bool Names(string source, SkillDefinition skill) =>
        source.Contains($"\"{skill.Key}\"", StringComparison.Ordinal)
        || Regex.IsMatch(source, $@"\bSkill(Motion)?Kind\.{skill.Kind}\b")
        || (skill.Kind == SkillKind.LeapStrike && source.Contains("SkillMotionKind.Leap", StringComparison.Ordinal))
        || (skill.Kind == SkillKind.DashStrike && source.Contains("SkillMotionKind.Dash", StringComparison.Ordinal))
        || Regex.IsMatch(source, @"foreach\s*\([^)]*\bShipped\.Skills\b");

    // What a test does when it casts.
    public const string Casts = @"\bSkillUseIntent\b|\bProcessAuthoritativeAction\b|\bCast\w*\(";

    // The search, shown on two made-up files: it takes the one that casts and checks, and refuses the one that only
    // expects the refusal.
    public static void ShowSearch(string id, SkillDefinition skill, string subjectText, params string[] every)
    {
        string good = $"[Fact]\npublic void T() {{ Use(new SkillUseIntent(\"{skill.Key}\")); {subjectText} }}\n";
        string refused = $"[Fact]\npublic void T() {{ Use(new SkillUseIntent(\"{skill.Key}\")); {subjectText} Says(\"unknown skill\"); }}\n";
        Assert.True(Missing([Counted(good)], [skill], every).Length == 0, $"{id}: the search does not take a made-up test of {skill.Key}");
        Assert.True(Missing([Counted(refused)], [skill], every).Length == 1, $"{id}: the search takes a test that only expects a refusal");
    }
}
