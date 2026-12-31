using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Models;

// R054: in the shipped houses (each of the three, as slice S07 is done) the windows are set back into the wall by at
// least 3 cm (see Facade). A window that stands proud or flush is not found, so the house shows none.
public class R054_WindowsAreRecessedTests
{
    [WorldLookFact("R054")]
    public void EveryHouseHasARecessedWindow()
    {
        string[] bad = ShippedModels.Load("R054", "props", ShippedModels.Houses)
            .Where(house => Count(house) == 0)
            .Select(house => house.Name)
            .ToArray();

        Assert.True(bad.Length == 0,
            $"R054: looked for a window set back {Facade.Step} m behind the wall, found none on: {string.Join(", ", bad)}");
    }

    [WorldLookFact("R054")]
    public void TheMeasureRefusesAFlushOrProudWindow()
    {
        Assert.Equal(1, Count(MadeHouse.WithOpenings(0f, 0.08f)));
        Assert.Equal(0, Count(MadeHouse.WithOpenings(0f, -0.05f)));
        Assert.Equal(0, Count(MadeHouse.WithOpenings(0f, 0.01f)));
    }

    private static int Count(ModelSoup house) =>
        Facade.Sides.Sum(side => Facade.Look(house.Faces, side)?.Recesses().Count(Facade.IsWindow) ?? 0);
}
