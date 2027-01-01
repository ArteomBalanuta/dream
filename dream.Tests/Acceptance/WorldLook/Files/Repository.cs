using System.Text.RegularExpressions;
using Dream.Tests.Integration;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Files;

// What the work tree holds. Paths are relative to its root, with '/'.
internal static partial class Repository
{
    public static string Root => RepoRoot.Find();

    // The files git knows or would add under these paths, so a file a build made and ignores is not among them.
    public static List<string> Files(params string[] paths)
    {
        using Scratch scratch = new();
        ToolRun run = Tool.Run(scratch, Root, TimeSpan.FromSeconds(60),
            ["git", "--no-optional-locks", "ls-files", "-z", "--cached", "--others", "--exclude-standard", "--", .. paths]);
        Assert.True(run.Passed, $"git could not list {string.Join(' ', paths)}: {run.Tail()}");
        return [.. run.Output.Split('\0', StringSplitOptions.RemoveEmptyEntries).Where(file => File.Exists(Full(file))).Distinct()];
    }

    public static string Full(string relative) => Path.Combine(Root, relative);

    public static string Read(string relative) => File.ReadAllText(Full(relative));

    // C# source without its comments, so a name that only a remark mentions does not count.
    public static string Code(string source) =>
        CommentOrText().Replace(source, match => match.Value.StartsWith('/') ? " " : match.Value);

    [GeneratedRegex("""//[^\n]*|/\*.*?\*/|@"(?:[^"]|"")*"|"(?:\\.|[^"\\\n])*"|'(?:\\.|[^'\\\n])+'""", RegexOptions.Singleline)]
    private static partial Regex CommentOrText();
}
