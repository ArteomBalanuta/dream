using Dream.Simulation.World;
using Dream.Simulation.World.Geometry;
using Dream.Tests.Support;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Pages;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R110_TheBuildPanelIsInTheStyleOfTheGameTests
{
    [WorldLookFact("R110")]
    public void Build_Mode_Shows_Its_Choices_In_Shipped_Art_And_Not_In_An_ImGui_Window()
    {
        // One button for Auto and one for each material that can be placed, at the least.
        int choices = BuildMaterialCatalog.Placeable.Count + 1;
        Assert.Empty(Faults(choices, [], choices));
        Assert.Equal(2, Faults(0, ["Build"], choices).Count);

        PlayLog play = Play.Log("R110");
        Assert.True(play.PiecesAtRest.Count > 0, "R110: no shipped sprite is on screen before build mode, so there is nothing to compare");
        List<string> faults = Faults(Measures.NewPieces(play.PiecesAtRest, play.PiecesBuilding), play.Windows["B"], choices);

        Assert.True(faults.Count == 0,
            "R110: looked for a build panel of shipped sprites and no ImGui window after key B; found: "
            + string.Join("; ", faults));
    }

    private static List<string> Faults(int newPieces, IReadOnlyList<string> windows, int choices)
    {
        List<string> faults = [];
        if (newPieces < choices)
        {
            faults.Add($"{newPieces} new sprite pieces on screen, at least {choices} expected");
        }

        if (windows.Count > 0)
        {
            faults.Add($"ImGui windows are drawn: {Measures.Say(windows)}");
        }

        return faults;
    }
}
