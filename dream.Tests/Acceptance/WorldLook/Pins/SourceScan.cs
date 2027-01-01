using System.Text.RegularExpressions;
using Dream.Tests.Integration;

namespace Dream.Tests.Acceptance.WorldLook.Pins;

// One source file of the game: its path under dream/ with forward slashes, and its text without comments and strings.
internal sealed record SourceFile(string Path, string Code)
{
    public static SourceFile Of(string path, string text) => new(path, Strip(text));

    public static IReadOnlyList<SourceFile> Game()
    {
        string root = System.IO.Path.Combine(RepoRoot.Find(), "dream");
        return
        [
            .. Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
                .Select(file => System.IO.Path.GetRelativePath(root, file).Replace('\\', '/'))
                .Where(path => !path.StartsWith("bin/", StringComparison.Ordinal) && !path.StartsWith("obj/", StringComparison.Ordinal))
                .Order(StringComparer.Ordinal)
                .Select(path => Of(path, File.ReadAllText(System.IO.Path.Combine(root, path))))
        ];
    }

    private static string Strip(string text) =>
        Regex.Replace(
            text,
            "\"\"\"[\\s\\S]*?\"\"\"|@\"(?:\"\"|[^\"])*\"|\"(?:\\\\.|[^\"\\\\\n])*\"|'(?:\\\\.|[^'\\\\\n])'|//[^\n]*|/\\*[\\s\\S]*?\\*/",
            match => match.Value.StartsWith('/') ? " " : "\"\"");
}
