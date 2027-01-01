using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Models;

// R051: in the shipped houses the beams stand out from the wall behind them by at least 3 cm (see Facade).
// At the base the studs stand 3.1 cm out, corner posts 5.8 cm and rails 3.5 cm.
public class R051_BeamsStandOutTests
{
    // Author's reading of "a house with beams": at least two beams seen from its four sides together.
    private const int Beams = 2;

    [WorldLookFact("R051")]
    public void EveryHouseHasBeamsStandingOut()
    {
        var bad = new List<string>();
        foreach (ModelSoup house in ShippedModels.Load("R051", "props", ShippedModels.Houses))
        {
            int beams = ProudBeams(house);
            if (beams < Beams)
            {
                bad.Add($"{house.Name} {beams}");
            }
        }

        Assert.True(bad.Count == 0,
            $"R051: looked for at least {Beams} beams standing {Facade.Step} m out of the wall, measured: {string.Join(", ", bad)}");
    }

    [WorldLookFact("R051")]
    public void TheMeasureRefusesFlushBeams()
    {
        Assert.True(ProudBeams(MadeHouse.WithBeams(0.05f)) >= Beams, "R051: the measure missed beams standing 5 cm out");
        Assert.Equal(0, ProudBeams(MadeHouse.WithBeams(0.01f)));
    }

    private static int ProudBeams(ModelSoup house) => Facade.Sides.Sum(side => Facade.Look(house.Faces, side)?.ProudBeams() ?? 0);
}
