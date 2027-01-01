using System.Text.RegularExpressions;
using Dream.Simulation.Content;
using Dream.Tests.Integration;

namespace Dream.Tests.Acceptance.NewSkills.Support.Authority;

// Which of the eight the project's own tests send hostile input to, read from their text. Lenient (own reading): a file
// counts when it makes cast requests and speaks of hostile input, and it casts a skill when it names it by key or kind,
// or goes through the rows of the content.
internal static class HostileTestSearch
{
    private const string Hostile = @"float\.NaN|PositiveInfinity|NegativeInfinity|1e39|BadAim|OutOfRange|[Hh]ostile";

    public static List<string> Missing(IEnumerable<string> sources, IEnumerable<string> keys)
    {
        List<string> open = [.. keys];
        foreach (string source in sources)
        {
            if (!source.Contains("SkillUseIntent", StringComparison.Ordinal) || !Regex.IsMatch(source, Hostile))
            {
                continue;
            }

            bool everyRow = Regex.IsMatch(source, @"(foreach|from)\s*\([^)]*\.Skills\b|\.Skills\s*\.\s*(Where|Select)\b");
            open.RemoveAll(key => everyRow || source.Contains($"\"{key}\"", StringComparison.Ordinal)
                || (ContentCatalog.Shipped.TryGetSkill(key, out SkillDefinition? row)
                    && Regex.IsMatch(source, $@"SkillKind\.{row!.Kind}\b")));
        }

        return open;
    }

    // Every test source of the project but the acceptance tests.
    public static IEnumerable<string> Sources()
    {
        string tests = Path.Combine(RepoRoot.Find(), "dream.Tests");
        return Directory.EnumerateFiles(tests, "*.cs", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(tests, path).Replace('\\', '/'))
            .Where(path => !path.StartsWith("Acceptance/", StringComparison.Ordinal)
                && !path.StartsWith("bin/", StringComparison.Ordinal) && !path.StartsWith("obj/", StringComparison.Ordinal))
            .Select(path => File.ReadAllText(Path.Combine(tests, path)));
    }
}
