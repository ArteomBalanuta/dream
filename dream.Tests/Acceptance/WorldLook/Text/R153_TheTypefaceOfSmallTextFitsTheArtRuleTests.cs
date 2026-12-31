using Dream.Tests.Integration;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Text;

[Collection(nameof(RenderThreadAffinityCollection))]
public sealed class R153_TheTypefaceOfSmallTextFitsTheArtRuleTests
{
    // Bar: decision D-19, the two font files that already ship and no new one.
    private static readonly string[] Allowed = ["Cinzel.ttf", "EBGaramond.ttf"];

    [WorldLookFact("R153")]
    public void No_Font_File_Ships_Beyond_The_Two()
    {
        string game = Path.Combine(RepoRoot.Find(), "dream");
        List<string> files = [.. Directory.EnumerateFiles(game, "*", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(game, file).Replace('\\', '/'))
            .Where(file => !file.StartsWith("bin/", StringComparison.Ordinal) && !file.StartsWith("obj/", StringComparison.Ordinal))];
        string? fault = FilesFault(files);
        Assert.True(fault == null, $"R153: {fault}");
    }

    // The other half of D-19: the small text is baked from one of the two, so it is not the font built into ImGui,
    // which is neither a file of the game nor made by its code.
    [WorldLookFact("R153")]
    public void Small_Text_Is_Baked_From_One_Of_The_Two()
    {
        string? fault = Faces.Fault(Faces.OnScreen("R153"));
        Assert.True(fault == null, $"R153: {fault}");
    }

    [WorldLookFact("R153")]
    public void The_Measures_Refuse_A_New_Font_File_And_The_Built_In_Face()
    {
        Assert.Null(FilesFault(["fonts/Cinzel.ttf", "fonts/EBGaramond.ttf", "fonts/README.md"]));
        Assert.NotNull(FilesFault(["fonts/Cinzel.ttf", "fonts/EBGaramond.ttf", "ui/pixel.otf"]));
        Assert.NotNull(FilesFault(["fonts/Cinzel.ttf"]));
        Assert.Null(Faces.Fault(Faces.Sample(Faces.Garamond, 13f)));
        Assert.NotNull(Faces.Fault(Faces.Sample(Faces.Pixel, 13f)));
    }

    // Null when the font files among these paths are the two, both in fonts/.
    private static string? FilesFault(IEnumerable<string> paths)
    {
        string[] fonts = [.. paths.Where(p => Path.GetExtension(p).ToLowerInvariant() is ".ttf" or ".otf" or ".ttc" or ".woff" or ".woff2" or ".fnt" or ".bdf")
            .Order(StringComparer.Ordinal)];
        return fonts.SequenceEqual(Allowed.Select(name => $"fonts/{name}"))
            ? null
            : $"looked for the font files fonts/Cinzel.ttf and fonts/EBGaramond.ttf and no other, found: {string.Join(", ", fonts)}";
    }
}
