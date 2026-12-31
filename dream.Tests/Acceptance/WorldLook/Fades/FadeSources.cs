using System.Text.RegularExpressions;
using Dream.Tests.Integration;

namespace Dream.Tests.Acceptance.WorldLook.Fades;

// Game and the title screen open a window, so their fades are looked for in their source.
internal static partial class FadeSources
{
    // Own reading: a fade belongs to a screen when the two are named within this many lines.
    private const int Near = 6;

    // True when a line of code names a fade with the screen's word close by. Comments do not count.
    public static bool Fades(string source, string screen)
    {
        string[] code = [.. source.Split('\n').Select(line => line.Split("//")[0])];
        for (int i = 0; i < code.Length; i++)
        {
            if (FadeName().IsMatch(code[i]))
            {
                int first = Math.Max(0, i - Near);
                string around = string.Join('\n', code[first..Math.Min(code.Length, i + Near + 1)]);
                if (around.Contains(screen, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
        }

        return false;
    }

    // All files of a class of the game, as one text.
    public static string Read(string folder, string name)
    {
        string[] files = Directory.GetFiles(Path.Combine(RepoRoot.Find(), "dream", folder), name + "*.cs", SearchOption.AllDirectories);
        return string.Join("\n\n\n\n\n\n\n\n\n\n\n\n\n", files.Order().Select(File.ReadAllText));
    }

    [GeneratedRegex(@"\w*Fad(e|ing)\w*|\bUiLayers\b|\bBeginLayer\b", RegexOptions.IgnoreCase)]
    private static partial Regex FadeName();
}
