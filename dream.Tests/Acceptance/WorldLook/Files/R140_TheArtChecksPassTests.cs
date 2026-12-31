using System.Text.RegularExpressions;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Files;

// The checks under tools/ui-assets/tests that concern this work, run with --fast in a temporary copy.
[Collection(Tool.LongRuns)]
public partial class R140_TheArtChecksPassTests
{
    private const string Checks = "tools/ui-assets/tests/";

    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(300);

    // Those that a slice's definition of done names, slowest first as measured at the base. Not among them: the checks
    // of the item icons and the iso sprites, which are not this work's, and check_look, which judges screenshots.
    private static readonly string[] Names =
    [
        "check_props", "check_char", "check_actors", "check_art", "check_ground_flora", "check_loader", "check_window",
        "check_ground_stone", "check_hud", "check_drops", "check_terrain", "check_ground_decals", "check_sources",
        "check_particles", "check_manifest", "check_menu", "check_fx"
    ];

    // What the base already reports and the slices need not repair ("no failure that the base does not have"), each as
    // the start of its line without line numbers. check_manifest is red at the base too, but the work has to stand on the
    // build that repairs it, so nothing of it is allowed.
    private static readonly Dictionary<string, string[]> Known = new()
    {
        ["check_sources"] =
        [
            "FAIL enginelook.py: reads '(_shader_dir() / name).read_text",
            "FAIL enginelook.py: reads '(_shader_dir() / \"clouds.glsl\").read_text",
            "FAIL enginelook.py: reads '(root / name).read_text"
        ],
        ["check_char"] = ["FAIL clipping: palette: Bone albedo", "FAIL clipping: held palette: Bone albedo"]
    };

    [WorldLookFact("R140")]
    public void The_Checks_Of_The_Shipped_Art_Pass()
    {
        List<string> present = [.. Repository.Files(Checks).Select(file => Path.GetFileNameWithoutExtension(file))];
        string[] gone = [.. Names.Where(name => !present.Contains(name))];
        Assert.True(gone.Length == 0, $"R140: looked for the checks in {Checks}, there is no {string.Join(' ', gone)}");

        using Scratch scratch = new();
        string copy = Path.Combine(scratch.Folder, "copy");
        ArtCopy.Make(copy, _ => true);
        string[] problems = new string[Names.Length];
        Parallel.For(0, Names.Length, new ParallelOptions { MaxDegreeOfParallelism = 2 }, i =>
            problems[i] = Problem(Names[i], Tool.Run(scratch, copy, Deadline, Tool.Python, "-B", $"{Checks}{Names[i]}.py", "--fast")));
        string[] failed = [.. problems.Where(problem => problem.Length > 0)];

        Assert.True(failed.Length == 0,
            $"R140: looked for every check of this work to pass; measured {failed.Length} of {Names.Length} that fail: "
            + string.Join("; ", failed));
    }

    [WorldLookFact("R140")]
    public void The_Measure_Allows_Only_What_The_Base_Reports()
    {
        const string Old = "FAIL enginelook.py:700: reads '(root / name).read_text(encoding=\"utf-8\")' - not a classified read";
        static ToolRun Ran(int code, string output) => new(code, false, TimeSpan.Zero, output);

        Assert.Empty(Problem("check_hud", Ran(0, "0 errors")));
        Assert.Empty(Problem("check_sources", Ran(1, Old + "\nsources: 1 problems")));
        Assert.NotEmpty(Problem("check_sources", Ran(1, Old + "\nFAIL gen_hud.py:3: imports scipy")));
        Assert.NotEmpty(Problem("check_hud", Ran(1, Old)));
        Assert.NotEmpty(Problem("check_sources", Ran(1, "Traceback (most recent call last):")));
        Assert.NotEmpty(Problem("check_sources", Ran(1, Old + "\nTraceback (most recent call last):")));
        Assert.NotEmpty(Problem("check_hud", new ToolRun(0, true, Deadline, "")));
    }

    // Empty when the check passed, or failed with nothing but what is known.
    private static string Problem(string name, ToolRun run)
    {
        if (run.Passed)
        {
            return "";
        }

        if (run.TimedOut)
        {
            return $"{name} did not end";
        }

        string[] failures = [.. run.Output.Split('\n').Select(line => LineNumber().Replace(line.Trim(), ":"))
            .Where(line => line.StartsWith("FAIL", StringComparison.Ordinal))];
        string[] known = Known.GetValueOrDefault(name, []);
        string[] news = [.. failures.Where(line => !known.Any(start => line.StartsWith(start, StringComparison.Ordinal)))];
        bool onlyKnown = failures.Length > 0 && news.Length == 0 && !run.Output.Contains("Traceback", StringComparison.Ordinal);
        return onlyKnown ? ""
            : $"{name} ({run.ExitCode}): {(news.Length > 0 ? string.Join(" | ", news.Take(3)) : run.Tail(300))}";
    }

    [GeneratedRegex(@":\d+:")]
    private static partial Regex LineNumber();
}
