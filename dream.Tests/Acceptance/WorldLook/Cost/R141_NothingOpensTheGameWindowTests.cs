using System.Text.Json;
using System.Text.RegularExpressions;
using Dream.Tests.Integration;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Cost;

// R141: agents do not open the game's window. No test of this folder, no script of tools/dev and no gate starts the game,
// a capture, a golden run or a visible window. Who took the pictures stays with the Mayor.
public sealed class R141_NothingOpensTheGameWindowTests
{
    // Comments and the text of strings, so that code and literals can be looked at apart.
    private static readonly Regex CommentOrText = new(
        "(?<comment>//[^\\n]*|/\\*[\\s\\S]*?\\*/)|(?<text>\"\"\"[\\s\\S]*?\"\"\"|@\"(?:\"\"|[^\"])*\"|\"(?:\\\\.|[^\"\\\\\\n])*\"|'(?:\\\\.|[^'\\\\\\n])')");

    private static readonly Regex OpensAWindow = new(@"\bnew\s+(Game|GameWindow)\s*\(|\bStartVisible\s*=\s*true\b|\bProgram\s*\.\s*Main\s*\(");

    private static readonly Regex StartsAProcess = new(@"\bProcess\s*\.\s*Start\b|\bProcessStartInfo\b");

    // A command that runs the game: its program, a capture, a golden run or the run recipes. "dotnet run" with a tool's
    // own project would also be one; none of these places has a use for it.
    private static readonly Regex RunsTheGame = new(
        @"capture\.ps1|golden[\\/]+run\.ps1|\bjust\s+(run|capture|golden)\b|\bdotnet(\.exe)?\s+run\b|Start-Process[^\n]*dream(\.exe|\.dll)",
        RegexOptions.IgnoreCase);

    private static readonly Regex NamesTheGame = new(@"dream\.(exe|dll)", RegexOptions.IgnoreCase);

    internal static bool SourceStartsTheGame(string source)
    {
        System.Text.StringBuilder literals = new();
        string code = CommentOrText.Replace(source, match =>
        {
            if (match.Groups["text"].Success)
            {
                literals.AppendLine(match.Value);
                return "\"\"";
            }

            return " ";
        });
        if (OpensAWindow.IsMatch(code) || (code.Contains("new NativeWindow") && !code.Contains("StartVisible = false")))
        {
            return true;
        }

        string text = literals.ToString();
        return StartsAProcess.IsMatch(code) && (RunsTheGame.IsMatch(text) || NamesTheGame.IsMatch(text));
    }

    // Scripts of tools/dev and of the gate, without their comments.
    internal static bool ScriptStartsTheGame(string script)
    {
        string code = Regex.Replace(script, @"<#[\s\S]*?#>", " ");
        code = Regex.Replace(code, @"^\s*#.*$", " ", RegexOptions.Multiline);
        return RunsTheGame.IsMatch(code);
    }

    [WorldLookFact("R141")]
    public void No_Test_Of_This_Folder_No_Developer_Script_And_No_Gate_Starts_The_Game()
    {
        string root = RepoRoot.Find();
        string tests = Path.Combine(root, "dream.Tests", "Acceptance", "WorldLook");
        string[] sources = Directory.GetFiles(tests, "*.cs", SearchOption.AllDirectories);
        string[] scripts = [.. Directory.GetFiles(Path.Combine(root, "tools", "dev"), "*", SearchOption.AllDirectories)
            .Where(file => Path.GetExtension(file) is ".ps1" or ".py" or ".sh" or ".cmd")];
        Assert.True(sources.Length > 0 && scripts.Length > 0, $"R141: looked for tests and scripts; found {sources.Length} and {scripts.Length}");

        List<string> faults =
        [
            .. sources.Where(file => SourceStartsTheGame(File.ReadAllText(file))),
            .. scripts.Where(file => ScriptStartsTheGame(File.ReadAllText(file)))
        ];

        // The gate lies outside the repository and is read only where it is there.
        const string Rig = "G:/gascity/rigs/dream";
        if (File.Exists($"{Rig}/delivery.json"))
        {
            using JsonDocument delivery = JsonDocument.Parse(File.ReadAllText($"{Rig}/delivery.json"));
            string[] commands = [.. delivery.RootElement.EnumerateObject()
                .Where(property => property.Name.EndsWith("_gate", StringComparison.Ordinal) || property.Name.EndsWith("_test", StringComparison.Ordinal))
                .SelectMany(property => property.Value.EnumerateArray())
                .Select(command => command.GetString()!)];
            Assert.True(commands.Length > 0, "R141: looked for the gate's commands in delivery.json; found none");
            faults.AddRange(commands.Where(command => RunsTheGame.IsMatch(command) || NamesTheGame.IsMatch(command)));
        }

        if (File.Exists($"{Rig}/bin/dream-gate") && ScriptStartsTheGame(File.ReadAllText($"{Rig}/bin/dream-gate")))
        {
            faults.Add($"{Rig}/bin/dream-gate");
        }

        Assert.True(faults.Count == 0, $"R141: looked for nothing that starts the game or a visible window; found {string.Join(", ", faults)}");
    }

    [WorldLookFact("R141")]
    public void The_Measure_Refuses_Code_Scripts_And_Commands_That_Start_The_Game()
    {
        Assert.True(SourceStartsTheGame("using Game game = new Game(version);"));
        Assert.True(SourceStartsTheGame("new NativeWindowSettings { StartVisible = true };"));
        Assert.True(SourceStartsTheGame("Process.Start(\"pwsh\", [\"-File\", \"tools/golden/run.ps1\"]);"));
        Assert.True(SourceStartsTheGame("ProcessStartInfo info = new(\"dream.exe\");"));
        Assert.False(SourceStartsTheGame("// never capture.ps1\nstring source = \"new Game(\"; Process.Start(\"git\");"));

        Assert.True(ScriptStartsTheGame("& .\\tools\\golden\\run.ps1"));
        Assert.True(ScriptStartsTheGame("dotnet run --project dream"));
        Assert.False(ScriptStartsTheGame("# just run\n<# capture.ps1 #>\n& $exe --db backup $dest"));
    }
}
