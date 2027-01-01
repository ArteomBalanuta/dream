using System.Reflection;
using System.Text.RegularExpressions;
using Dream.Application;
using Dream.Client.Menu;
using Dream.Configuration;
using Dream.Rendering.Ui.Menu;
using Dream.Tests.Integration;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Text;

// The sliders of the Options pages, and whether a value set on one is still there after the client's file was
// written and read again.
internal static class SettingRows
{
    // Rows kept from one press to the next by rounding to the slider's step and to the three decimals of the file.
    private const float Kept = 0.002f;

    // Null when a slider with the word in its label holds its lowest value, one between and its highest, each of
    // them read back from a fresh set of rows. reopen builds the rows from what was saved last.
    public static string? Fault(Func<List<MenuOptionRow>> reopen, string word, Func<float, float, bool> ends, string wanted)
    {
        List<MenuOptionRow> rows = reopen();
        MenuOptionRow? row = Find(rows, word);
        if (row == null)
        {
            return $"looked for a slider of Options with \"{word}\" in its label, found the rows: {string.Join(", ", rows.Select(r => r.Label))}";
        }

        if (!ends(row.Min, row.Max))
        {
            return $"looked for a slider {wanted}, \"{row.Label}\" runs from {row.Min} to {row.Max}";
        }

        foreach (float unit in new[] { 0f, 0.75f, 1f })
        {
            MenuOptionRow pressed = Find(reopen(), word)!;
            float value = pressed.FromUnit(unit);
            if (unit is > 0f and < 1f && (value <= pressed.Min || value >= pressed.Max))
            {
                return $"looked for a value between the ends of \"{row.Label}\", its step of {pressed.Step} gives none";
            }

            pressed.SetValue!(value);
            pressed.Commit?.Invoke();
            float read = Find(reopen(), word)!.GetValue!();
            if (Math.Abs(read - value) > Kept)
            {
                return $"looked for \"{row.Label}\" to hold {value} after save and load, read {read}";
            }
        }

        return null;
    }

    // The rows of every page MenuOptionRows builds, over the client's own file, which starts as a new one.
    public static string? FaultInTheGame(string id, string word, Func<float, float, bool> ends, string wanted)
    {
        string folder = Directory.CreateTempSubdirectory("dream-look-text-").FullName;
        try
        {
            string path = Path.Combine(folder, "desktop-client.txt");
            return Fault(() => Rows(id, path), word, ends, wanted);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    // Whether this source hands the frame's choices to the drawing code; a comment does not count.
    public static bool Publishes(string source) =>
        Regex.IsMatch(Regex.Replace(source, @"//[^\n]*|/\*.*?\*/", "", RegexOptions.Singleline), @"\bLookSettings\s*\.\s*Publish\s*\(");

    // Game opens a window, so what it does in a frame is read from its source.
    public static void AssertGamePublishes(string id)
    {
        string[] files = Directory.GetFiles(Path.Combine(RepoRoot.Find(), "dream", "Application"), "Game*.cs");
        Assert.True(files.Length > 0, $"{id}: no source of Game found");
        Assert.True(files.Any(file => Publishes(File.ReadAllText(file))),
            $"{id}: looked for LookSettings.Publish in the source of Game, so that the saved value is what LookSettings.Current gives in the next frame, found it in none of {files.Length} files");
    }

    // A made-up page with one slider: what Commit saves is what the next page shows, unless the row forgets.
    public static Func<List<MenuOptionRow>> MadeUp(string label, float min, float max, float start, bool saves = true)
    {
        float saved = start;
        return () =>
        {
            float held = saved;
            return
            [
                MenuOptionRow.Slider(label, min, max, 0.05f, () => held, value => held = value,
                    commit: () => saved = saves ? held : saved)
            ];
        };
    }

    private static MenuOptionRow? Find(List<MenuOptionRow> rows, string word) =>
        rows.Find(row => row.Kind == MenuOptionKind.Slider && row.Label.Contains(word, StringComparison.OrdinalIgnoreCase));

    private static List<MenuOptionRow> Rows(string id, string path)
    {
        Late late = new(id);
        DesktopClientConfig config = (DesktopClientConfig)late.Call(typeof(DesktopClientTextConfig), "LoadOrCreate", path)!;
        GameSettings settings = (GameSettings)late.With(config).Make(typeof(GameSettings), new Vector2i(1280, 720));
        Action persist = () => late.Call(typeof(DesktopClientTextConfig), "Save", path, config);
        Late wired = late.With(config, settings, persist);
        List<MenuOptionRow> rows = [];
        foreach (string page in typeof(MenuOptionRows).GetMethods(BindingFlags.Public | BindingFlags.Static)
                     .Where(m => typeof(IEnumerable<MenuOptionRow>).IsAssignableFrom(m.ReturnType)).Select(m => m.Name).Distinct())
        {
            rows.AddRange((IEnumerable<MenuOptionRow>)wired.Call(typeof(MenuOptionRows), page)!);
        }

        Assert.True(rows.Count > 0, $"{id}: MenuOptionRows built no row");
        return rows;
    }
}
