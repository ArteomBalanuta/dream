namespace Dream.Tests.Acceptance.WorldLook.Pages;

// What the tests of this folder measure, as functions of plain data.
internal static class Measures
{
    // ImGui's own two lists carry the cursor, the damage numbers and the world labels; every other list is a window.
    public static string[] DeveloperWindows(IEnumerable<string> owners) =>
        [.. owners.Where(name => name is not ("##Background" or "##Foreground")).Distinct().Order()];

    public static string Say(IReadOnlyList<string> windows) => windows.Count == 0 ? "none" : string.Join(", ", windows);

    // Sprite pieces that are on screen now and were not before.
    public static int NewPieces<T>(IEnumerable<T> before, IEnumerable<T> after) => after.Except(before).Count();
}

// A screen in the style of the game: the shipped panel and buttons, and nothing of ImGui. What is wrong with it, or none.
internal static class ScreenMeasure
{
    public static List<string> Faults((bool Panel, bool Button) art, IReadOnlyList<string> windows)
    {
        List<string> faults = [];
        if (!art.Panel)
        {
            faults.Add("no corner of a shipped panel is in the picture");
        }

        if (!art.Button)
        {
            faults.Add("no corner of a shipped button is in the picture");
        }

        if (windows.Count > 0)
        {
            faults.Add($"ImGui windows are drawn: {Measures.Say(windows)}");
        }

        return faults;
    }
}
