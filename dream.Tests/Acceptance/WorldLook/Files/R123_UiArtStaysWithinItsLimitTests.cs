using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Files;

public class R123_UiArtStaysWithinItsLimitTests
{
    // The specification's limit for dream/ui (5.4).
    private const long Limit = 16_000_000;

    // What the decisions leave for everything outside items/, so the items of the graphics work keep their room.
    private const long OutsideItemsLimit = 9_477_319;

    [WorldLookFact("R123")]
    public void The_Tracked_Art_Of_dream_ui_Is_Within_Its_Limits()
    {
        List<(string Path, long Bytes)> files =
            [.. Repository.Files("dream/ui").Select(file => (file, new FileInfo(Repository.Full(file)).Length))];
        Assert.True(files.Any(IsItem) && files.Any(file => !IsItem(file)),
            $"R123: looked for the art of dream/ui, found {files.Count} files");

        string problem = Problem(files);

        Assert.True(problem.Length == 0, $"R123: {problem}");
    }

    [WorldLookFact("R123")]
    public void The_Measure_Refuses_A_Folder_Over_Either_Limit()
    {
        Assert.Empty(Problem([("dream/ui/items/items.png", 6_000_000), ("dream/ui/hud/hud.png", 9_000_000)]));
        Assert.Contains("in all", Problem([("dream/ui/items/items.png", 8_000_000), ("dream/ui/hud/hud.png", 8_000_001)]));
        Assert.Contains("outside items", Problem([("dream/ui/hud/hud.png", 9_477_320)]));
    }

    private static bool IsItem((string Path, long Bytes) file) => file.Path.StartsWith("dream/ui/items/", StringComparison.Ordinal);

    private static string Problem(IReadOnlyCollection<(string Path, long Bytes)> files)
    {
        long all = files.Sum(file => file.Bytes);
        long outside = files.Where(file => !IsItem(file)).Sum(file => file.Bytes);
        return string.Join("; ", new[]
        {
            all > Limit ? $"looked for at most {Limit} bytes in all, measured {all}" : "",
            outside > OutsideItemsLimit ? $"looked for at most {OutsideItemsLimit} bytes outside items/, measured {outside}" : ""
        }.Where(text => text.Length > 0));
    }
}
