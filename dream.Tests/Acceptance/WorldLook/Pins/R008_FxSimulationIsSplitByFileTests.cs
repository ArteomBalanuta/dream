using System.Text.RegularExpressions;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Pins;

public sealed class R008_FxSimulationIsSplitByFileTests
{
    private const string Effects = "Rendering/Effects/";

    [WorldLookFact("R008")]
    public void FxSimulationIsPartialInSeveralFilesOfTheEffectsFolderAndNowhereElse()
    {
        IReadOnlyList<SourceFile> game = SourceFile.Game();

        string? fault = Fault(game);

        Assert.True(fault == null, $"R008: looked for FxSimulation as a partial class in two or more files of {Effects} and in no other; {fault}");
    }

    // The bar is the requirement R008: several files, none outside effects. The measure can turn green, and refuses
    // each way of not meeting it.
    [WorldLookFact("R008")]
    public void TheMeasureAcceptsASplitClassAndRefusesOneFileAStrangerAndAWholeClass()
    {
        SourceFile first = SourceFile.Of(Effects + "FxSimulation.cs", "public sealed partial class FxSimulation { }");
        SourceFile second = SourceFile.Of(Effects + "FxSimulation.Hits.cs", "public sealed partial class FxSimulation { }");
        SourceFile stranger = SourceFile.Of("Client/Scenes/PlayScene.More.cs", "partial class FxSimulation { }");
        SourceFile whole = SourceFile.Of(Effects + "FxSimulation.Fire.cs", "public sealed class FxSimulation { }");
        SourceFile talk = SourceFile.Of(Effects + "FxSimulation.Talk.cs", "// partial class FxSimulation");

        Assert.Null(Fault([first, second]));
        Assert.NotNull(Fault([first]));
        Assert.NotNull(Fault([first, talk]));
        Assert.NotNull(Fault([first, second, stranger]));
        Assert.NotNull(Fault([first, second, whole]));
        Assert.NotNull(Fault([]));
    }

    private static string? Fault(IReadOnlyList<SourceFile> files)
    {
        List<(string Path, bool Partial)> declarations =
        [
            .. files.SelectMany(file => Regex.Matches(file.Code, @"(\bpartial\s+)?\bclass\s+FxSimulation\b")
                .Select(match => (file.Path, match.Groups[1].Success)))
        ];
        string found = declarations.Count == 0 ? "no file" : string.Join(", ", declarations.Select(d => d.Partial ? d.Path : d.Path + " (not partial)"));
        bool met = declarations.Count >= 2
            && declarations.All(d => d.Partial && d.Path.StartsWith(Effects, StringComparison.Ordinal));
        return met ? null : $"it is declared in {declarations.Count}: {found}";
    }
}
