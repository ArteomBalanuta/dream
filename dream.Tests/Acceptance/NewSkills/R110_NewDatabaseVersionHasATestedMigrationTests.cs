using Dream.Tests.Acceptance.NewSkills.Support.Saves;
using Dream.Tests.Server.Persistence.Migrations;
using Dream.Tests.Integration;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

// R110: when the database needs a new version, a migration takes existing data to it and has a test.
public sealed class R110_NewDatabaseVersionHasATestedMigrationTests
{
    // The database version of the base 5139049e.
    private const int BaseVersion = 18;

    [NewSkillsAcceptanceFact("R110")]
    public void EveryMigrationAboveTheBaseHasATest()
    {
        string[] migrations = [.. Directory.GetFiles(MigrationTestDatabase.MigrationsDirectory, "*.sql").Select(Path.GetFileNameWithoutExtension)!];
        Assert.True(migrations.Length >= BaseVersion, $"R110: {migrations.Length} migrations ship, fewer than the {BaseVersion} of the base");
        string tests = Path.Combine(RepoRoot.Find(), "dream.Tests");
        string own = Path.Combine(tests, "Acceptance", "NewSkills") + Path.DirectorySeparatorChar;
        string built = Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar;
        (string, string)[] sources =
        [
            .. Directory.EnumerateFiles(tests, "*.cs", SearchOption.AllDirectories)
                .Where(path => !path.StartsWith(own, StringComparison.OrdinalIgnoreCase) && !path.Contains(built, StringComparison.Ordinal))
                .Select(path => (Path.GetFileName(path), File.ReadAllText(path)))
        ];
        Assert.True(sources.Length > 100, $"R110: only {sources.Length} test sources were found");

        string[] untested = Untested(migrations, sources);

        Assert.True(untested.Length == 0, $"R110: no test names the new migration {string.Join(", ", untested)}");
    }

    [NewSkillsAcceptanceFact("R110")]
    public void ANewMigrationThatNoTestNamesIsRefused()
    {
        string[] migrations = ["0018_risen_skeleton_kind", "0019_skill_marks"];
        (string, string)[] silent = [("WorldsMigrationTests.cs", "// 0003_worlds.sql")];
        (string, string)[] naming = [("AnyTests.cs", "Run(\"0019_skill_marks.sql\");")];
        (string, string)[] namedByFile = [("SkillMarksMigrationTests.cs", "")];

        Assert.True(Untested(migrations, silent).SequenceEqual(["0019_skill_marks"]), "R110: a migration without a test passed");
        Assert.True(Untested(migrations, naming).Length == 0, "R110: a test that names the script failed");
        Assert.True(Untested(migrations, namedByFile).Length == 0, "R110: a test file named after the migration failed");
    }

    // A test names a migration by its script's name, as Migration<number>, or in its file name, as the tests of the
    // shipped migrations do (SpawnCampsMigrationTests).
    private static string[] Untested(IEnumerable<string> migrations, IReadOnlyList<(string File, string Text)> tests) =>
    [
        .. migrations.Where(name =>
        {
            int version = int.Parse(name.AsSpan(0, 4), System.Globalization.CultureInfo.InvariantCulture);
            string pascal = string.Concat(name[5..].Split('_').Select(word => char.ToUpperInvariant(word[0]) + word[1..]));
            return version > BaseVersion && !tests.Any(test =>
                test.Text.Contains(name, StringComparison.Ordinal)
                || test.Text.Contains($"Migration{version:D4}", StringComparison.Ordinal)
                || test.File.Contains(pascal + "Migration", StringComparison.Ordinal));
        })
    ];
}
