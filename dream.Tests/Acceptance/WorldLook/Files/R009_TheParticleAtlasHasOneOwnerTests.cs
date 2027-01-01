using System.Text.RegularExpressions;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Files;

public partial class R009_TheParticleAtlasHasOneOwnerTests
{
    private const string Picture = "particles.png";

    // The requirement: the atlas is split before the slices share it, or has one owner. Measured: one script writes the
    // picture, and at most one file of the game turns a cell into a name. The list of the cells itself may stand beside it.
    [WorldLookFact("R009")]
    public void One_Script_Writes_The_Atlas_And_One_Place_Names_Its_Cells()
    {
        // The checks only read it; previews are no script.
        List<(string Path, string Text)> scripts = [.. Repository.Files("tools")
            .Where(file => file.EndsWith(".py", StringComparison.Ordinal) && !file.StartsWith("tools/ui-assets/tests/", StringComparison.Ordinal))
            .Select(file => (file, Repository.Read(file)))];
        List<(string Path, string Text)> code = [.. Repository.Files("dream")
            .Where(file => file.EndsWith(".cs", StringComparison.Ordinal))
            .Select(file => (file, Repository.Read(file)))];

        List<string> writers = Writers(scripts);
        List<string> places = Places(code);

        Assert.True(writers.Count > 0 && code.Any(file => file.Text.Contains(Picture, StringComparison.Ordinal)),
            $"R009: looked for the script that writes {Picture} and the code that draws it, found {writers.Count} scripts");
        Assert.True(writers.Count == 1 && places.Count <= 1,
            $"R009: looked for one script that writes {Picture} and at most one file that names its cells; measured "
            + $"{writers.Count} scripts ({string.Join(' ', writers)}) and {places.Count} files ({string.Join(' ', places)})");
    }

    [WorldLookFact("R009")]
    public void The_Measure_Accepts_One_Owner_And_Refuses_Two()
    {
        (string, string)[] one =
        [
            ("Atlas.cs", "public enum FxFrame : byte { Spark0 = 0 }"),
            ("Cells.cs", "const float Spark = (float)FxFrame.Spark0;"),
            ("Fire.cs", "instance.Frame = FxCells.Spark; // FxFrame.Spark0")
        ];
        Assert.Equal(["Cells.cs"], Places(one));
        Assert.Equal(["Cells.cs", "Smoke.cs"], Places([.. one, ("Smoke.cs", "instance.Frame = 12f;")]));
        Assert.Equal(["Cells.cs", "Dust.cs"], Places([.. one, ("Dust.cs", "var cell = (FxFrame)8;")]));
        Assert.Equal(["a.py"], Writers([("a.py", "save(out / \"particles.png\")"), ("b.py", "# particles.png is a's")]));
        Assert.Equal(2, Writers([("a.py", "save('particles.png')"), ("b.py", "save(out / \"particles.png\")")]).Count);
    }

    private static List<string> Writers(IEnumerable<(string Path, string Text)> scripts) =>
        [.. scripts.Where(script => AtlasText().IsMatch(script.Text)).Select(script => script.Path)];

    private static List<string> Places(IEnumerable<(string Path, string Text)> code) =>
        [.. code.Where(file => NamesACell().IsMatch(Repository.Code(file.Text))).Select(file => file.Path)];

    // The name as a text of its own, as a script writes it to save or load the file.
    [GeneratedRegex("""["']particles\.png["']""")]
    private static partial Regex AtlasText();

    // A member of the cell list, all of them at once, or a bare cell number.
    [GeneratedRegex(@"\bFxFrame\.\w|using\s+static\s+[\w.]*\bFxFrame\b|\(FxFrame\)\s*\d|\bFrame\s*=\s*\d")]
    private static partial Regex NamesACell();
}
