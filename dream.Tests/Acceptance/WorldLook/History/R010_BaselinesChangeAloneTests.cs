using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.History;

public sealed class R010_BaselinesChangeAloneTests
{
    // The start of the system.
    private const string Start = "1fbfac0d";

    private const string Baselines = "tools/golden/baselines";

    private static readonly Lazy<IReadOnlyList<Change>> Repository = new(Read);

    private sealed record Change(string Sha, string[] Files);

    // Null when some commit changes a baseline and none of those changes anything under dream/.
    private static string? Fault(IReadOnlyList<Change> commits)
    {
        Change[] baseline = commits
            .Where(commit => commit.Files.Any(file => file.StartsWith(Baselines + "/", StringComparison.Ordinal)))
            .ToArray();
        string[] mixed = baseline
            .Where(commit => commit.Files.Any(file => file.StartsWith("dream/", StringComparison.Ordinal)))
            .Select(commit => $"{commit.Sha[..Math.Min(8, commit.Sha.Length)]} changes dream/ too")
            .ToArray();
        return baseline.Length == 0 ? "no commit changes a baseline yet"
            : mixed.Length == 0 ? null
            : string.Join("; ", mixed);
    }

    [WorldLookFact("R010")]
    public void A_Commit_That_Records_Baselines_Changes_No_Game_File()
    {
        Change pictures = new("aaaa", [Baselines + "/spawn-noon/frame.png", "docs/ledger/work-log/pictures.md"]);
        Change code = new("bbbb", ["dream/Application/Game.cs"]);
        Change mixed = new("cccc", [Baselines + "/spawn-noon/frame.png", "dream/shaders/lighting.glsl"]);
        Assert.True(Fault([code, pictures]) == null, "R010: the measure refuses pictures recorded on their own");
        Assert.True(Fault([pictures, mixed]) != null, "R010: the measure accepts pictures and game code in one commit");
        Assert.True(Fault([code]) != null, "R010: the measure accepts a history without a new baseline");

        string? fault = Fault(GitReader.Require("R010", Repository));

        // Origin: the requirement and spec 6; single commits, as a landing holds pictures and code together.
        Assert.True(fault == null, $"R010: looked for commits since {Start} that change {Baselines} and nothing under dream/, measured: {fault}");
    }

    private static IReadOnlyList<Change> Read()
    {
        // A line that begins with @ is a commit; the others are all the files it changes.
        string[] lines = GitReader.Read(
            File.ReadAllLines,
            "log", "--no-merges", "--full-diff", "--no-renames", "--name-only", "--format=@%H", $"{Start}..HEAD", "--", Baselines);
        List<(string Sha, List<string> Files)> commits = [];
        foreach (string line in lines.Where(line => line.Length > 0))
        {
            if (line[0] == '@')
            {
                commits.Add((line[1..], []));
            }
            else
            {
                commits[^1].Files.Add(line);
            }
        }

        return commits.Select(commit => new Change(commit.Sha, [.. commit.Files])).ToList();
    }
}
